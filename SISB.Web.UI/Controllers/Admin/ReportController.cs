using Microsoft.AspNetCore.Authorization;

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Web.UI.ViewModels.Report;
using SISB.Framework.Time;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager")]

    public class ReportController : Controller
    {
        private readonly ApplicationDbContext _context;

        public ReportController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            string reportType = "sales",
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? search = null,
            int page = 1,
            bool exportAll = false,
            bool printAll = false)
        {
            var today = BangladeshTime.Today;
            var from = (fromDate ?? today.AddDays(-29)).Date;
            var to = (toDate ?? today).Date;

            string? dateValidationError = null;
            if (from > today.Date)
                dateValidationError = "From date cannot be in the future.";
            else if (to > today.Date)
                dateValidationError = "To date cannot be in the future.";
            else if (from > to)
                dateValidationError = "From date cannot be after To date.";

            ViewBag.DateValidationError = dateValidationError;
            if (dateValidationError != null)
            {
                from = today.Date.AddDays(-29);
                to = today.Date;
            }

            var model = new ReportViewModel
            {
                ReportType = reportType,
                FromDate = from,
                ToDate = to,
                Search = search ?? string.Empty
            };

            var fromUtc = BangladeshTime.ToUtc(from);
            var endUtc = BangladeshTime.ToUtc(to.AddDays(1));
            var canViewCosts = User.IsInRole("Owner");

            switch (reportType.ToLowerInvariant())
            {
                // =====================================
                // SALES REPORT
                // =====================================
                case "sales":
                    {
                        var query = _context.Sales
                            .AsNoTracking()
                            .Where(s =>
                                s.SaleDate >= fromUtc &&
                                s.SaleDate < endUtc &&
                                s.Status == SaleStatus.Confirmed);

                        var itemQuery = _context.SaleItems
                            .AsNoTracking()
                            .Where(i =>
                                i.Sale.SaleDate >= fromUtc &&
                                i.Sale.SaleDate < endUtc &&
                                i.Sale.Status == SaleStatus.Confirmed);

                        if (!string.IsNullOrWhiteSpace(search))
                        {
                            query = query.Where(s =>
                                s.InvoiceNo.Contains(search) ||
                                (s.Customer != null && s.Customer.Name.Contains(search)) ||
                                (s.CreatedByUser != null && s.CreatedByUser.FullName.Contains(search)) ||
                                s.Items.Any(i => i.Product.Name.Contains(search)));

                            itemQuery = itemQuery.Where(i =>
                                i.Sale.InvoiceNo.Contains(search) ||
                                (i.Sale.Customer != null && i.Sale.Customer.Name.Contains(search)) ||
                                (i.Sale.CreatedByUser != null && i.Sale.CreatedByUser.FullName.Contains(search)) ||
                                i.Product.Name.Contains(search));
                        }

                        // Keep invoice-level totals separate from the item rows so
                        // multi-item invoices do not inflate the report summary.
                        var salesSummary = await query
                            .Select(s => new
                            {
                                s.Total,
                                Balance = s.Total - s.PaidAmount
                            })
                            .ToListAsync();

                        var saleItems = await itemQuery
                            .OrderByDescending(i => i.Sale.SaleDate)
                            .ThenBy(i => i.Sale.InvoiceNo)
                            .ThenBy(i => i.Product.Name)
                            .Select(i => new ReportRowViewModel
                            {
                                Reference = i.Sale.InvoiceNo,
                                Name = i.Product.Name,
                                CustomerName = i.Sale.Customer != null
                                    ? i.Sale.Customer.Name
                                    : "Walk-in Customer",
                                SalesStaffName = i.Sale.CreatedByUser != null
                                    ? (i.Sale.CreatedByUser.FullName != string.Empty
                                        ? i.Sale.CreatedByUser.FullName
                                        : i.Sale.CreatedByUser.UserName ?? "Unknown staff")
                                    : "Unknown staff",
                                Date = i.Sale.SaleDate,
                                Status = i.Sale.Status.ToString(),
                                Quantity = i.Quantity,
                                UnitPrice = i.UnitPrice,
                                Amount = (i.Quantity * i.UnitPrice) - i.Discount
                            })
                            .ToListAsync();

                        model.Rows = saleItems;
                        model.TotalRecords = saleItems.Count;
                        model.TotalAmount = salesSummary.Sum(x => x.Total);
                        model.SecondaryAmount = salesSummary.Sum(x => x.Balance);
                        model.ThirdAmount = salesSummary.Count == 0
                            ? 0
                            : salesSummary.Average(x => x.Total);

                        break;
                    }

                // STOCK SUMMARY
                // =====================================
                case "stock":
                    {
                        var query = _context.Products
                            .AsNoTracking()
                            .Where(p => p.IsActive);

                        if (!string.IsNullOrWhiteSpace(search))
                        {
                            query = query.Where(p =>
                                p.Name.Contains(search) ||
                                p.SKU.Contains(search));
                        }

                        var products = await query
                            .OrderBy(p => p.Name)
                            .Select(p => new ReportRowViewModel
                            {
                                Reference = p.SKU,
                                Name = p.Name,
                                Category = p.Category.Name,
                                Quantity = p.StockCount,
                                UnitPrice = canViewCosts ? p.SellingPrice : 0m,
                                Cost = canViewCosts ? p.WAC : 0m,
                                Amount = canViewCosts ? p.StockCount * p.WAC : 0m,
                                Status = p.StockCount <= 0
                                    ? "Out of stock"
                                    : p.StockCount <= p.ReorderLevel
                                        ? "Low stock"
                                        : "In stock"
                            })
                            .ToListAsync();

                        model.Rows = products;
                        model.TotalRecords = products.Count;
                        model.TotalAmount = canViewCosts ? products.Sum(x => x.Amount) : 0m;
                        model.SecondaryAmount = products.Sum(x => x.Quantity);
                        model.ThirdAmount = products.Count(x =>
                            x.Status == "Low stock" ||
                            x.Status == "Out of stock");

                        break;
                    }

                // =====================================
                // STOCK LEDGER
                // =====================================
                case "ledger":
                    {
                        var query = _context.StockMovements
                            .AsNoTracking()
                            .Where(m =>
                                m.CreatedAt >= fromUtc &&
                                m.CreatedAt < endUtc);

                        if (!string.IsNullOrWhiteSpace(search))
                        {
                            query = query.Where(m =>
                                m.Product.Name.Contains(search) ||
                                (m.ReferenceType != null &&
                                 m.ReferenceType.Contains(search)) ||
                                (m.Reason != null &&
                                 m.Reason.Contains(search)));
                        }

                        var movements = await query
                            .OrderByDescending(m => m.CreatedAt)
                            .Select(m => new ReportRowViewModel
                            {
                                Reference = m.ReferenceType ?? "-",
                                Name = m.Product.Name,
                                Date = m.CreatedAt,
                                Status = m.Type.ToString(),
                                Quantity = m.Quantity,
                                Amount = m.Quantity
                            })
                            .ToListAsync();

                        model.Rows = movements;
                        model.TotalRecords = movements.Count;
                        model.TotalAmount = movements
                            .Where(x => x.Quantity > 0)
                            .Sum(x => x.Quantity);
                        model.SecondaryAmount = Math.Abs(movements
                            .Where(x => x.Quantity < 0)
                            .Sum(x => x.Quantity));

                        break;
                    }

                // =====================================
                // PURCHASE REPORT
                // =====================================
                case "purchase":
                    {
                        var query = _context.PurchaseOrders
                            .AsNoTracking()
                            .Where(p =>
                                p.OrderDate >= fromUtc &&
                                p.OrderDate < endUtc);

                        if (!string.IsNullOrWhiteSpace(search))
                        {
                            query = query.Where(p =>
                                p.PoNumber.Contains(search) ||
                                p.Supplier.Name.Contains(search));
                        }

                        var purchases = await query
                            .OrderByDescending(p => p.OrderDate)
                            .Select(p => new ReportRowViewModel
                            {
                                Reference = p.PoNumber,
                                Name = p.Supplier.Name,
                                Date = p.OrderDate,
                                Status = p.Status.ToString(),
                                Amount = p.TotalAmount
                            })
                            .ToListAsync();

                        model.Rows = purchases;
                        model.TotalRecords = purchases.Count;
                        model.TotalAmount = purchases.Sum(x => x.Amount);

                        break;
                    }

                // =====================================
                // SUPPLIER PAYABLES
                // =====================================
                case "payables":
                    {
                        var suppliers = await _context.Suppliers
                            .AsNoTracking()
                            .Where(s => s.IsActive)
                            .Where(s => string.IsNullOrWhiteSpace(search) ||
                                        s.Name.Contains(search))
                            .OrderBy(s => s.Name)
                            .Select(s => new ReportRowViewModel
                            {
                                Reference = s.SupplierId.ToString(),
                                Name = s.Name,
                                Status = s.PaymentTerms ?? "-",
                                Balance = s.Balance,
                                Amount = s.Balance
                            })
                            .ToListAsync();

                        model.Rows = suppliers;
                        model.TotalRecords = suppliers.Count;
                        model.TotalAmount = suppliers.Sum(x => x.Balance);

                        break;
                    }

                // =====================================
                // CUSTOMER DUES
                // =====================================
                case "dues":
                    {
                        var customers = await _context.Customers
                            .AsNoTracking()
                            .Where(c => c.IsActive)
                            .Where(c => string.IsNullOrWhiteSpace(search) ||
                                        c.Name.Contains(search) ||
                                        (c.Phone != null && c.Phone.Contains(search)))
                            .OrderBy(c => c.Name)
                            .Select(c => new ReportRowViewModel
                            {
                                Reference = c.Phone ?? "-",
                                Name = c.Name,
                                Balance = c.DueBalance,
                                Amount = c.CreditLimit,
                                Status = c.DueBalance >= c.CreditLimit &&
                                         c.CreditLimit > 0
                                    ? "Credit limit reached"
                                    : "Active"
                            })
                            .ToListAsync();

                        model.Rows = customers;
                        model.TotalRecords = customers.Count;
                        model.TotalAmount = customers.Sum(x => x.Balance);

                        break;
                    }

                default:
                    model.ReportType = "sales";
                    return RedirectToAction(nameof(Index));
            }

            var totalRows = model.Rows.Count;
            const int pageSize = 20;
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalRows / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);

            ViewBag.PrintAll = printAll;
            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = totalRows;
            ViewBag.TotalPages = totalPages;

            if (!exportAll && !printAll)
            {
                model.Rows = model.Rows
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToList();
            }

            return View("~/Views/Report/Index.cshtml", model);
        }

        // =====================================
        // CSV EXPORT
        // =====================================

        [HttpGet]
        public async Task<IActionResult> ExportCsv(
            string reportType = "sales",
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? search = null)
        {
            var today = BangladeshTime.Today.Date;
            var exportFrom = (fromDate ?? today.AddDays(-29)).Date;
            var exportTo = (toDate ?? today).Date;

            if (exportFrom > today || exportTo > today || exportFrom > exportTo)
                return BadRequest("Choose a valid report date range. Dates cannot be in the future and From must be on or before To.");

            var result = await Index(
                reportType,
                fromDate,
                toDate,
                search,
                1,
                true
            );

            if (result is not ViewResult view ||
                view.Model is not ReportViewModel model)
            {
                return BadRequest("Unable to generate report.");
            }

            var csv = new System.Text.StringBuilder();

            if (model.ReportType == "sales")
            {
                csv.AppendLine("Invoice No,Product,Customer,Sales Staff,Date,Status,Quantity,Unit Price,Item Line Total (excluding invoice discount)");
                foreach (var row in model.Rows)
                {
                    var values = new[]
                    {
                        row.Reference,
                        row.Name,
                        row.CustomerName,
                        row.SalesStaffName,
                        row.Date == default ? "" : BangladeshTime.Format(row.Date, "yyyy-MM-dd HH:mm"),
                        row.Status,
                        row.Quantity.ToString("0.###"),
                        row.UnitPrice.ToString("0.00"),
                        row.Amount.ToString("0.00")
                    };
                    csv.AppendLine(string.Join(",", values.Select(EscapeCsv)));
                }
            }
            else if (model.ReportType == "stock" && !User.IsInRole("Owner"))
            {
                csv.AppendLine("SKU,Product,Category,Quantity,Status");
                foreach (var row in model.Rows)
                {
                    var values = new[]
                    {
                        row.Reference,
                        row.Name,
                        row.Category,
                        row.Quantity.ToString("0.###"),
                        row.Status
                    };
                    csv.AppendLine(string.Join(",", values.Select(EscapeCsv)));
                }
            }
            else
            {
                csv.AppendLine(
                    "Reference,Name,Category,Date,Status,Quantity,Unit Price,Cost,Amount,Balance"
                );

                foreach (var row in model.Rows)
                {
                    var values = new[]
                    {
                        row.Reference,
                        row.Name,
                        row.Category,
                        row.Date == default ? "" : BangladeshTime.Format(row.Date, "yyyy-MM-dd HH:mm"),
                        row.Status,
                        row.Quantity.ToString("0.###"),
                        row.UnitPrice.ToString("0.00"),
                        row.Cost.ToString("0.00"),
                        row.Amount.ToString("0.00"),
                        row.Balance.ToString("0.00")
                    };
                    csv.AppendLine(string.Join(",", values.Select(EscapeCsv)));
                }
            }

            var bytes = System.Text.Encoding.UTF8.GetPreamble()
                .Concat(System.Text.Encoding.UTF8.GetBytes(csv.ToString()))
                .ToArray();

            return File(
                bytes,
                "text/csv",
                $"{model.ReportType}-report-{BangladeshTime.Now:yyyyMMddHHmmss}.csv"
            );
        }

        private static string EscapeCsv(string? value)
        {
            value ??= string.Empty;

            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
