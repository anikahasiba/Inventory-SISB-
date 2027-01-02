
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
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
                            s.Status != SaleStatus.Voided)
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

        [Authorize(Roles = "Sales Staff")]
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadDropdowns();

            return View(new SaleViewModel
            {
                PaymentMethod = PaymentMethod.Cash
            });
        }

        [Authorize(Roles = "Sales Staff")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(SaleViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized();

            if (model.Items == null || !model.Items.Any())
                ModelState.AddModelError("", "Please add at least one product.");

            if (!Enum.IsDefined(typeof(PaymentMethod), model.PaymentMethod) ||
                model.PaymentMethod == PaymentMethod.SslCommerz)
                ModelState.AddModelError(nameof(model.PaymentMethod), "Select a supported payment method.");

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

                if (total > 0m && model.PaidAmount >= total)
                    ModelState.AddModelError(nameof(model.PaidAmount), "A fully paid sale must use Cash, Card or Mobile Banking instead of Credit.");

                if (model.PaidAmount > 0m &&
                    model.InitialPaymentMethod is not (PaymentMethod.Cash or PaymentMethod.Card or PaymentMethod.MobileBanking))
                    ModelState.AddModelError(nameof(model.InitialPaymentMethod), "Choose Cash, Card or Mobile Banking for the deposit received now.");

                if (model.PaidAmount > 0m &&
                    model.InitialPaymentMethod is (PaymentMethod.Card or PaymentMethod.MobileBanking) &&
                    string.IsNullOrWhiteSpace(model.InitialPaymentReferenceNumber))
                    ModelState.AddModelError(nameof(model.InitialPaymentReferenceNumber), "Enter the card or mobile banking reference for the deposit.");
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
                InvoiceNo = "INV-" + BangladeshTime.Now.ToString("yyyyMMddHHmmssfff"),
                CustomerId = model.CustomerId,
                SaleDate = DateTime.UtcNow,
                Subtotal = subtotal,
                Discount = discountAmount,
                Total = total,
                PaymentMethod = model.PaymentMethod,
                InitialPaymentMethod = model.InitialPaymentMethod,
                InitialPaymentReferenceNumber = string.IsNullOrWhiteSpace(model.InitialPaymentReferenceNumber)
                    ? null
                    : model.InitialPaymentReferenceNumber.Trim(),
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
                sale.CreatedBy != User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier))
                return Forbid();

            return View(sale);
        }

        [HttpGet]
        public async Task<IActionResult> ExportCsv(
            string? search = null,
            string? paymentMethod = null,
            string? status = null,
            string? date = null)
        {
            var sales = await _saleFacade.GetSalesAsync();

            // Sales Staff can export only invoices created by their own account.
            if (User.IsInRole("Sales Staff"))
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                sales = sales.Where(s => s.CreatedBy == userId).ToList();
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                sales = sales.Where(s =>
                    s.InvoiceNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (s.Customer?.Name?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (s.CreatedByUser?.FullName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    s.PaymentMethod.ToString().Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    s.Status.ToString().Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    s.Items.Any(i => (i.Product?.Name?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                                     i.Quantity.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                    s.Total.ToString("N2", CultureInfo.CurrentCulture).Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    s.PaidAmount.ToString("N2", CultureInfo.CurrentCulture).Contains(term, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            if (Enum.TryParse<PaymentMethod>(paymentMethod, true, out var selectedPayment) &&
                Enum.IsDefined(typeof(PaymentMethod), selectedPayment))
            {
                sales = sales.Where(s => s.PaymentMethod == selectedPayment).ToList();
            }

            if (Enum.TryParse<SaleStatus>(status, true, out var selectedStatus) &&
                Enum.IsDefined(typeof(SaleStatus), selectedStatus))
            {
                sales = sales.Where(s => s.Status == selectedStatus).ToList();
            }

            if (!string.IsNullOrWhiteSpace(date))
            {
                if (!DateTime.TryParseExact(
                    date,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var selectedDate))
                    return BadRequest("Enter a valid date in yyyy-MM-dd format.");

                if (selectedDate.Date > BangladeshTime.Today)
                    return BadRequest("A sales export date cannot be in the future.");

                sales = sales.Where(s =>
                    BangladeshTime.ToBangladesh(s.SaleDate).Date == selectedDate.Date).ToList();
            }

            var csv = new System.Text.StringBuilder();
            csv.AppendLine("Invoice No,Sale Date,Customer,Sales Staff,Products,Item Count,Subtotal,Discount,Total,Paid,Due,Payment Method,Status");

            foreach (var sale in sales.OrderByDescending(s => s.SaleDate))
            {
                var products = string.Join(" | ", sale.Items.Select(item =>
                    $"{item.Product?.Name ?? "Unknown product"} x {item.Quantity.ToString("0.###", CultureInfo.InvariantCulture)}"));

                var values = new[]
                {
                    sale.InvoiceNo,
                    BangladeshTime.Format(sale.SaleDate, "yyyy-MM-dd HH:mm"),
                    sale.Customer?.Name ?? "Walk-in Customer",
                    string.IsNullOrWhiteSpace(sale.CreatedByUser?.FullName)
                        ? sale.CreatedByUser?.UserName ?? "Unknown"
                        : sale.CreatedByUser.FullName,
                    products,
                    sale.Items.Count.ToString(CultureInfo.InvariantCulture),
                    sale.Subtotal.ToString("0.00", CultureInfo.InvariantCulture),
                    sale.Discount.ToString("0.00", CultureInfo.InvariantCulture),
                    sale.Total.ToString("0.00", CultureInfo.InvariantCulture),
                    sale.PaidAmount.ToString("0.00", CultureInfo.InvariantCulture),
                    (sale.Total - sale.PaidAmount).ToString("0.00", CultureInfo.InvariantCulture),
                    sale.PaymentMethod.ToString(),
                    sale.Status.ToString()
                };

                csv.AppendLine(string.Join(",", values.Select(EscapeCsv)));
            }

            var bytes = System.Text.Encoding.UTF8.GetPreamble()
                .Concat(System.Text.Encoding.UTF8.GetBytes(csv.ToString()))
                .ToArray();

            return File(
                bytes,
                "text/csv; charset=utf-8",
                $"sales-export-{BangladeshTime.Now:yyyyMMddHHmmss}.csv");
        }

        private static string EscapeCsv(string? value)
        {
            value ??= string.Empty;

            // Prevent spreadsheet formulas from being executed when a CSV is opened.
            if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
                value = "'" + value;

            return "\"" + value.Replace("\"", "\"\"") + "\"";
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
