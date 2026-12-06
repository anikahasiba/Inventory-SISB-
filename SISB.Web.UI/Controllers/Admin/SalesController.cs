using Microsoft.AspNetCore.Authorization;
﻿
using System.Security.Claims;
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
        public async Task<IActionResult> Index(
            string? search,
            string? paymentMethod,
            string? status,
            DateTime? date,
            int page = 1)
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

            var filteredSales = sales.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                filteredSales = filteredSales.Where(s =>
                    s.InvoiceNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (s.Customer?.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            if (!string.IsNullOrWhiteSpace(paymentMethod))
                filteredSales = filteredSales.Where(s =>
                    s.PaymentMethod.ToString().Equals(paymentMethod, StringComparison.OrdinalIgnoreCase));

            if (!string.IsNullOrWhiteSpace(status))
                filteredSales = filteredSales.Where(s =>
                    s.Status.ToString().Equals(status, StringComparison.OrdinalIgnoreCase));

            if (date.HasValue)
                filteredSales = filteredSales.Where(s => s.SaleDate.Date == date.Value.Date);

            var orderedSales = filteredSales
                .OrderByDescending(s => s.SaleDate)
                .ThenByDescending(s => s.SaleId)
                .ToList();

            const int pageSize = 10;
            var totalPages = Math.Max(1, (int)Math.Ceiling(orderedSales.Count / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);

            ViewBag.Search = search;
            ViewBag.PaymentMethod = paymentMethod;
            ViewBag.Status = status;
            ViewBag.Date = date?.ToString("yyyy-MM-dd");
            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = orderedSales.Count;
            ViewBag.TotalPages = totalPages;

            return View(orderedSales
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList());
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

            if (model.Discount < 0 || model.Discount > subtotal)
                ModelState.AddModelError(
                    nameof(model.Discount),
                    "Discount cannot exceed the subtotal.");

            var canApproveDiscount = User.IsInRole("Owner") || User.IsInRole("Manager");
            if (!canApproveDiscount && subtotal > 0 && model.Discount > subtotal * 0.10m)
                ModelState.AddModelError(
                    nameof(model.Discount),
                    "Discounts above 10% require Manager approval.");

            var total = subtotal - model.Discount;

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
            else if (model.PaidAmount != total)
            {
                ModelState.AddModelError(nameof(model.PaidAmount), "Cash, card and mobile banking sales must be paid in full. Use Credit for an outstanding balance.");
            }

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
                sale.CreatedBy != User.FindFirstValue(ClaimTypes.NameIdentifier))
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
