
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.ViewModels;
using SISB.Framework.Time;

namespace SISB.Web.UI.Controllers.Admin
{
    [Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager,Sales Staff")]
    public class SalesController : Controller
    {
        private readonly ISaleFacade _saleFacade;
        private readonly IProductFacade _productFacade;
        private readonly ICustomerFacade _customerFacade;
        private readonly ISslCommerzPaymentService _sslCommerzPaymentService;

        public SalesController(
            ISaleFacade saleFacade,
            IProductFacade productFacade,
            ICustomerFacade customerFacade,
            ISslCommerzPaymentService sslCommerzPaymentService)
        {
            _saleFacade = saleFacade;
            _productFacade = productFacade;
            _customerFacade = customerFacade;
            _sslCommerzPaymentService = sslCommerzPaymentService;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int page = 1)
        {
            var sales = await _saleFacade.GetSalesAsync();

            if (User.IsInRole("Sales Staff"))
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                sales = sales.Where(s => s.CreatedBy == userId).ToList();
            }

            var today = sales
                .Where(s => BangladeshTime.ToBangladesh(s.SaleDate).Date == BangladeshTime.Today &&
                            s.Status == SaleStatus.Confirmed)
                .ToList();

            ViewBag.TodayTotal = today.Sum(s => s.Total);
            ViewBag.TodayPaid = today.Sum(s => s.PaidAmount);
            ViewBag.TodayInvoices = today.Count;
            sales = sales.OrderByDescending(s => s.SaleDate).ToList();
            const int pageSize = 10;
            var totalItems = sales.Count;
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = totalItems;
            ViewBag.TotalPages = totalPages;
            return View(sales.Skip((page - 1) * pageSize).Take(pageSize).ToList());
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadDropdowns();

            return View(new SaleViewModel
            {
                PaymentMethod = PaymentMethod.Cash
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(SaleViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized();

            if (model.Items == null || !model.Items.Any())
                ModelState.AddModelError("", "Please add at least one product.");

            var products = await _productFacade.GetProductsAsync();

            decimal subtotal = 0;
            var saleItems = new List<SaleItem>();

            if (model.Items != null)
            {
                foreach (var line in model.Items)
                {
                    var product = products.FirstOrDefault(
                        p => p.ProductId == line.ProductId && p.IsActive);

                    if (product == null)
                    {
                        ModelState.AddModelError("", "A selected product is invalid.");
                        continue;
                    }

                    if (line.Quantity <= 0 ||
                        line.Quantity != decimal.Truncate(line.Quantity))
                    {
                        ModelState.AddModelError("",
                            $"Enter a valid whole quantity for {product.Name}.");
                        continue;
                    }

                    if (line.Quantity > product.StockCount)
                    {
                        ModelState.AddModelError("",
                            $"Insufficient stock for {product.Name}. Available: {product.StockCount}.");
                        continue;
                    }

                    if (line.UnitPrice <= 0)
                    {
                        ModelState.AddModelError("",
                            $"Enter a valid price for {product.Name}.");
                        continue;
                    }

                    var canOverridePrice = User.IsInRole("Owner") || User.IsInRole("Manager");
                    if (!canOverridePrice &&
                        decimal.Round(line.UnitPrice, 2) != decimal.Round(product.SellingPrice, 2))
                    {
                        ModelState.AddModelError("",
                            $"Sales Staff cannot override the selling price for {product.Name}.");
                        continue;
                    }

                    if (!canOverridePrice && line.UnitPrice < product.WAC)
                    {
                        ModelState.AddModelError("",
                            $"Selling below weighted average cost for {product.Name} requires Manager approval.");
                        continue;
                    }

                    subtotal += line.Quantity * line.UnitPrice;

                    saleItems.Add(new SaleItem
                    {
                        ProductId = product.ProductId,
                        Quantity = line.Quantity,
                        UnitPrice = line.UnitPrice,
                        UnitCost = product.WAC,
                        Discount = 0
                    });
                }
            }

            var canApproveDiscount = User.IsInRole("Owner") || User.IsInRole("Manager");
            if (model.DiscountPercentage < 0 || model.DiscountPercentage > 100)
                ModelState.AddModelError(
                    nameof(model.DiscountPercentage),
                    "Discount percentage must be between 0 and 100.");

            if (!canApproveDiscount && model.DiscountPercentage > 10)
                ModelState.AddModelError(
                    nameof(model.DiscountPercentage),
                    "Discounts above 10% require Manager approval.");

            // Persist the computed currency discount in Sale.Discount for compatibility.
            var discountAmount = decimal.Round(subtotal * model.DiscountPercentage / 100m, 2, MidpointRounding.AwayFromZero);
            var total = subtotal - discountAmount;

            if (model.PaidAmount < 0 || model.PaidAmount > total)
                ModelState.AddModelError(
                    nameof(model.PaidAmount),
                    "Paid amount must be between zero and the total.");

            Customer? selectedCustomer = null;
            if (model.CustomerId.HasValue)
            {
                selectedCustomer = await _customerFacade.GetCustomerByIdAsync(model.CustomerId.Value);
                if (selectedCustomer == null || !selectedCustomer.IsActive)
                    ModelState.AddModelError(nameof(model.CustomerId), "Select an active customer.");
            }

            if (model.PaymentMethod == PaymentMethod.Credit)
            {
                if (selectedCustomer == null)
                    ModelState.AddModelError(nameof(model.CustomerId), "A customer is required for credit sales.");
                else if (selectedCustomer.DueBalance + (total - model.PaidAmount) > selectedCustomer.CreditLimit)
                    ModelState.AddModelError(nameof(model.PaidAmount), "This sale would exceed the customer's credit limit.");
            }
            else if (model.PaymentMethod != PaymentMethod.SslCommerz && model.PaidAmount != total)
            {
                ModelState.AddModelError(nameof(model.PaidAmount), "Cash, card and mobile banking sales must be paid in full. Use Credit for an outstanding balance.");
            }

            if (model.PaymentMethod == PaymentMethod.SslCommerz &&
                (selectedCustomer == null || string.IsNullOrWhiteSpace(selectedCustomer.Email) ||
                 string.IsNullOrWhiteSpace(selectedCustomer.Phone)))
            {
                ModelState.AddModelError(nameof(model.CustomerId),
                    "SSLCOMMERZ requires a selected customer with an email address and phone number.");
            }

            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(model);
            }

            var sale = new Sale
            {
                InvoiceNo = "INV-" + BangladeshTime.Now.ToString("yyyyMMddHHmmssfff"),
                CustomerId = model.CustomerId,
                SaleDate = DateTime.UtcNow,
                Subtotal = subtotal,
                Discount = discountAmount,
                Total = total,
                PaymentMethod = model.PaymentMethod,
                PaidAmount = model.PaymentMethod == PaymentMethod.SslCommerz ? 0m : model.PaidAmount,
                Status = SaleStatus.Confirmed,
                CreatedBy = userId,
                Items = saleItems
            };

            try
            {
                if (model.PaymentMethod == PaymentMethod.SslCommerz)
                {
                    var successUrl = Url.Action("Success", "SslCommerz", null, Request.Scheme)!;
                    var failUrl = Url.Action("Failure", "SslCommerz", null, Request.Scheme)!;
                    var cancelUrl = Url.Action("Cancel", "SslCommerz", null, Request.Scheme)!;
                    var ipnUrl = Url.Action("Ipn", "SslCommerz", null, Request.Scheme)!;
                    var gatewayUrl = await _sslCommerzPaymentService.InitiateAsync(
                        sale, selectedCustomer!, successUrl, failUrl, cancelUrl, ipnUrl);
                    return Redirect(gatewayUrl);
                }

                await _saleFacade.AddSaleAsync(sale);
                TempData["SuccessMessage"] = "Sale saved successfully!";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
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
                sale.CreatedBy != User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier))
                return Forbid();

            return View(sale);
        }

        private async Task LoadDropdowns()
        {
            var products = await _productFacade.GetProductsAsync();
            var customers = await _customerFacade.GetCustomersAsync();

            ViewBag.Products = products
                .Where(p => p.IsActive)
                .Select(p => new SelectListItem
                {
                    Value = p.ProductId.ToString(),
                    Text = $"{p.Name} | Stock: {p.StockCount} | ৳{p.SellingPrice:N2}"
                })
                .ToList();

            ViewBag.Customers = new SelectList(
                customers.Where(c => c.IsActive),
                "CustomerId",
                "Name");
        }
    }
}
