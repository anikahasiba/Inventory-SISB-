using Microsoft.AspNetCore.Authorization;
﻿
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

            var today = sales
                .Where(s => s.SaleDate.Date == DateTime.Today &&
                            s.Status != SaleStatus.Voided)
                .ToList();

            ViewBag.TodayTotal = today.Sum(s => s.Total);
            ViewBag.TodayPaid = today.Sum(s => s.PaidAmount);
            ViewBag.TodayInvoices = today.Count;

            return View(sales);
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
            var activeCustomers = await _customerFacade.GetCustomersAsync();

            if (model.CustomerId.HasValue &&
                !activeCustomers.Any(c => c.CustomerId == model.CustomerId.Value && c.IsActive))
            {
                ModelState.AddModelError(nameof(model.CustomerId), "Select an active customer.");
            }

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

                    // Never trust a client-posted price. Use the current catalog price.
                    var unitPrice = product.SellingPrice;
                    if (unitPrice <= 0)
                    {
                        ModelState.AddModelError("",
                            $"{product.Name} does not have a valid selling price.");
                        continue;
                    }

                    subtotal += line.Quantity * unitPrice;

                    saleItems.Add(new SaleItem
                    {
                        ProductId = product.ProductId,
                        Quantity = line.Quantity,
                        UnitPrice = unitPrice,
                        UnitCost = product.WAC,
                        Discount = 0
                    });
                }
            }

            if (model.Discount < 0 || model.Discount > subtotal)
                ModelState.AddModelError(
                    nameof(model.Discount),
                    "Discount cannot exceed the subtotal.");

            var total = subtotal - model.Discount;

            if (model.PaidAmount < 0 || model.PaidAmount > total)
                ModelState.AddModelError(
                    nameof(model.PaidAmount),
                    "Paid amount must be between zero and the total.");

            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(model);
            }

            var sale = new Sale
            {
                InvoiceNo = "INV-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"),
                CustomerId = model.CustomerId,
                SaleDate = DateTime.UtcNow,
                Subtotal = subtotal,
                Discount = model.Discount,
                Total = total,
                PaymentMethod = model.PaymentMethod,
                PaidAmount = model.PaidAmount,
                Status = SaleStatus.Confirmed,
                CreatedBy = userId,
                Items = saleItems
            };

            try
            {
                await _saleFacade.AddSaleAsync(sale);

                TempData["SuccessMessage"] = "Sale saved successfully!";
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
