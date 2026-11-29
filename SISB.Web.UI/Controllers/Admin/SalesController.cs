using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.ViewModels;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager,Sales Staff")]
    public class SalesController : Controller
    {
        private static readonly TimeSpan BangladeshOffset = TimeSpan.FromHours(6);

        private readonly ISaleFacade _saleFacade;
        private readonly IProductFacade _productFacade;
        private readonly ICustomerFacade _customerFacade;

        public SalesController(
            ISaleFacade saleFacade,
            IProductFacade productFacade,
            ICustomerFacade customerFacade)
        {
            _saleFacade = saleFacade;
            _productFacade = productFacade;
            _customerFacade = customerFacade;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var sales = await _saleFacade.GetSalesAsync();
            if (User.IsInRole("Sales Staff"))
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                sales = sales.Where(s => s.CreatedBy == userId).ToList();
            }

            var todayLocal = DateTime.UtcNow.Add(BangladeshOffset).Date;
            var startUtc = DateTime.SpecifyKind(todayLocal - BangladeshOffset, DateTimeKind.Utc);
            var endUtc = DateTime.SpecifyKind(todayLocal.AddDays(1) - BangladeshOffset, DateTimeKind.Utc);

            var todaySales = sales.Where(s =>
                s.SaleDate >= startUtc && s.SaleDate < endUtc &&
                s.Status != SaleStatus.Draft && s.Status != SaleStatus.Voided).ToList();

            ViewBag.TodayTotal = todaySales.Sum(s => s.Total);
            ViewBag.TodayPaid = todaySales.Sum(s => s.PaidAmount);
            ViewBag.TodayDue = todaySales.Sum(s => Math.Max(0m, s.Total - s.PaidAmount));
            ViewBag.TodayInvoices = todaySales.Count;

            return View(sales);
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadDropdowns();
            return View(new SaleViewModel { PaymentMethod = PaymentMethod.Cash });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(SaleViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized();

            model.Items ??= new List<SaleLineViewModel>();
            var validLines = model.Items.Where(i => i.ProductId > 0).ToList();
            if (validLines.Count == 0)
                ModelState.AddModelError(nameof(model.Items), "Please add at least one product.");

            var products = await _productFacade.GetProductsAsync();
            var customers = await _customerFacade.GetCustomersAsync();

            if (model.CustomerId.HasValue &&
                !customers.Any(c => c.CustomerId == model.CustomerId.Value && c.IsActive))
                ModelState.AddModelError(nameof(model.CustomerId), "Select an active customer.");

            decimal subtotal = 0m;
            var saleItems = new List<SaleItem>();

            foreach (var group in validLines.GroupBy(i => i.ProductId))
            {
                var product = products.FirstOrDefault(p =>
                    p.ProductId == group.Key && p.IsActive);

                if (product == null)
                {
                    ModelState.AddModelError("", "A selected product is invalid or inactive.");
                    continue;
                }

                var requested = group.Sum(line => line.Quantity);
                if (group.Any(line => line.Quantity <= 0 ||
                    line.Quantity != decimal.Truncate(line.Quantity)) ||
                    requested > product.StockCount)
                {
                    ModelState.AddModelError("",
                        $"Enter a whole quantity for {product.Name}. Requested: {requested}, available: {product.StockCount}.");
                    continue;
                }

                if (product.SellingPrice <= 0)
                {
                    ModelState.AddModelError("", $"{product.Name} has no valid selling price.");
                    continue;
                }

                foreach (var line in group)
                {
                    subtotal += line.Quantity * product.SellingPrice;
                    saleItems.Add(new SaleItem
                    {
                        ProductId = product.ProductId,
                        Quantity = line.Quantity,
                        UnitPrice = product.SellingPrice,
                        UnitCost = product.WAC,
                        Discount = 0m
                    });
                }
            }

            if (model.Discount < 0 || model.Discount > subtotal)
                ModelState.AddModelError(nameof(model.Discount), "Discount cannot exceed the subtotal.");

            var total = Math.Max(0m, subtotal - model.Discount);
            if (model.PaidAmount < 0 || model.PaidAmount > total)
                ModelState.AddModelError(nameof(model.PaidAmount), "Paid amount must be between zero and the total.");

            if (model.PaidAmount < total && !model.CustomerId.HasValue)
                ModelState.AddModelError(nameof(model.CustomerId),
                    "Select a customer when recording an unpaid or partially paid sale.");

            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(model);
            }

            var sale = new Sale
            {
                CustomerId = model.CustomerId,
                PaymentMethod = model.PaymentMethod,
                PaidAmount = model.PaidAmount,
                Discount = model.Discount,
                Status = SaleStatus.Confirmed,
                CreatedBy = userId,
                Items = saleItems
            };

            try
            {
                await _saleFacade.AddSaleAsync(sale);
                TempData["SuccessMessage"] = "Sale saved. Stock and customer balance were updated.";
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError("", "Unable to save sale: " + ex.Message);
                await LoadDropdowns();
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var sale = await _saleFacade.GetSaleByIdAsync(id);
            if (sale == null)
                return NotFound();

            if (User.IsInRole("Sales Staff") &&
                sale.CreatedBy != User.FindFirstValue(ClaimTypes.NameIdentifier))
                return Forbid();

            return View(sale);
        }

        private async Task LoadDropdowns()
        {
            var products = (await _productFacade.GetProductsAsync())
                .Where(p => p.IsActive && p.StockCount > 0)
                .OrderBy(p => p.Name)
                .Select(p => new SelectListItem
                {
                    Value = p.ProductId.ToString(),
                    Text = $"{p.Name} | Stock: {p.StockCount} {p.Unit} | ৳{p.SellingPrice:N2}"
                }).ToList();

            var customers = await _customerFacade.GetCustomersAsync();
            ViewBag.Products = products;
            ViewBag.Customers = new SelectList(
                customers.Where(c => c.IsActive).OrderBy(c => c.Name),
                "CustomerId", "Name");
        }
    }
}