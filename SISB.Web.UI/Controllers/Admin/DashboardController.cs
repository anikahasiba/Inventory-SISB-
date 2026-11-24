
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Web.UI.ViewModels.Dashboard;

namespace SISB.Web.UI.Controllers.Admin
{
    public class DashboardController : Controller
    {
        private readonly ApplicationDbContext _context;

        public DashboardController(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index(string period = "30days")
        {
            var today = DateTime.Today;
            var tomorrow = today.AddDays(1);

            // =====================================
            // 1. DETERMINE CHART PERIOD
            // =====================================

            DateTime chartStartDate;
            DateTime chartEndDate = tomorrow;

            switch (period)
            {
                case "7days":
                    chartStartDate = today.AddDays(-6);
                    break;

                case "90days":
                    chartStartDate = today.AddDays(-89);
                    break;

                case "12months":
                    chartStartDate = new DateTime(
                        today.Year,
                        today.Month,
                        1
                    ).AddMonths(-11);
                    break;

                default:
                    period = "30days";
                    chartStartDate = today.AddDays(-29);
                    break;
            }

            ViewBag.SelectedPeriod = period;

            var model = new DashboardViewModel();

            // =====================================
            // 2. PRODUCT / INVENTORY SUMMARY
            // =====================================

            var products = await _context.Products
                .AsNoTracking()
                .Where(p => p.IsActive)
                .Select(p => new
                {
                    p.StockCount,
                    p.ReorderLevel,
                    p.WAC
                })
                .ToListAsync();

            model.StockValue = products.Sum(p =>
                p.StockCount * p.WAC);

            model.OutOfStockCount = products.Count(p =>
                p.StockCount <= 0);

            model.LowStockCount = products.Count(p =>
                p.StockCount > 0 &&
                p.StockCount <= p.ReorderLevel);

            // =====================================
            // 3. TODAY'S SALES AND PROFIT
            // =====================================

            var todaySales = await _context.Sales
                .AsNoTracking()
                .Include(s => s.Items)
                .Where(s =>
                    s.SaleDate >= today &&
                    s.SaleDate < tomorrow &&
                    s.Status == SaleStatus.Confirmed)
                .ToListAsync();

            model.TodaySales = todaySales.Sum(s => s.Total);

            model.TodayProfit = todaySales.Sum(s =>
                s.Items.Sum(i =>
                    (i.Quantity * i.UnitPrice)
                    - i.Discount
                    - (i.Quantity * i.UnitCost))
                - s.Discount
            );

            // =====================================
            // 4. STOCK ALERTS
            // =====================================

            model.ExpiringSoonCount = await _context.Alerts
                .AsNoTracking()
                .CountAsync(a => a.Type == AlertType.Expiry);

            model.DeadStockCount = await _context.Alerts
                .AsNoTracking()
                .CountAsync(a => a.Type == AlertType.DeadStock);

            // =====================================
            // 5. DYNAMIC SALES CHART
            // =====================================

            var salesForChart = await _context.Sales
                .AsNoTracking()
                .Where(s =>
                    s.SaleDate >= chartStartDate &&
                    s.SaleDate < chartEndDate &&
                    s.Status == SaleStatus.Confirmed)
                .Select(s => new
                {
                    s.SaleDate,
                    s.Total
                })
                .ToListAsync();

            if (period == "12months")
            {
                // Group sales by year and month.

                var salesByMonth = salesForChart
                    .GroupBy(s => new
                    {
                        s.SaleDate.Year,
                        s.SaleDate.Month
                    })
                    .ToDictionary(
                        g => (g.Key.Year, g.Key.Month),
                        g => g.Sum(s => s.Total)
                    );

                for (int i = 0; i < 12; i++)
                {
                    var month = chartStartDate.AddMonths(i);

                    model.SalesChartLabels.Add(
                        month.ToString("MMM yyyy")
                    );

                    model.SalesChartValues.Add(
                        salesByMonth.TryGetValue(
                            (month.Year, month.Month),
                            out var amount)
                            ? amount
                            : 0
                    );
                }
            }
            else
            {
                // Group sales by individual date.

                var salesByDate = salesForChart
                    .GroupBy(s => s.SaleDate.Date)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Sum(s => s.Total)
                    );

                var totalDays = period == "7days" ? 7 :
                                period == "90days" ? 90 : 30;

                for (int i = 0; i < totalDays; i++)
                {
                    var date = chartStartDate.AddDays(i);

                    model.SalesChartLabels.Add(
                        date.ToString("dd MMM")
                    );

                    model.SalesChartValues.Add(
                        salesByDate.TryGetValue(
                            date.Date,
                            out var amount)
                            ? amount
                            : 0
                    );
                }
            }

            // =====================================
            // 6. TOP 5 SELLING PRODUCTS
            // Last 30 days
            // =====================================

            var topProductsStartDate = today.AddDays(-29);

            var soldItems = await _context.SaleItems
                .AsNoTracking()
                .Where(i =>
                    i.Sale.SaleDate >= topProductsStartDate &&
                    i.Sale.SaleDate < tomorrow &&
                    i.Sale.Status == SaleStatus.Confirmed)
                .Select(i => new
                {
                    i.Product.Name,
                    i.Product.SKU,
                    i.Product.Unit,
                    i.Quantity,
                    i.UnitPrice,
                    i.Discount
                })
                .ToListAsync();

            model.TopProducts = soldItems
                .GroupBy(i => new
                {
                    i.Name,
                    i.SKU,
                    i.Unit
                })
                .Select(g => new TopSellingProductViewModel
                {
                    ProductName = g.Key.Name,
                    SKU = g.Key.SKU,
                    Unit = g.Key.Unit,
                    QuantitySold = g.Sum(i => i.Quantity),
                    Revenue = g.Sum(i =>
                        (i.Quantity * i.UnitPrice) - i.Discount)
                })
                .OrderByDescending(p => p.QuantitySold)
                .Take(5)
                .ToList();

            // =====================================
            // 7. RECENT SALES
            // =====================================

            var recentSales = await _context.Sales
                .AsNoTracking()
                .Where(s => s.Status == SaleStatus.Confirmed)
                .OrderByDescending(s => s.SaleDate)
                .Take(5)
                .Select(s => new
                {
                    s.InvoiceNo,
                    s.Total,
                    s.PaidAmount,
                    s.SaleDate
                })
                .ToListAsync();

            model.RecentSales = recentSales
                .Select(s => new RecentSaleViewModel
                {
                    InvoiceNo = s.InvoiceNo,
                    Total = s.Total,
                    PaidAmount = s.PaidAmount,
                    SaleDate = s.SaleDate,
                    PaymentStatus = s.PaidAmount >= s.Total
                        ? "Paid"
                        : "Due"
                })
                .ToList();

            // =====================================
            // 8. AI SMART REORDER
            // =====================================

            var reorderSuggestions = await _context.ReorderSuggestions
                .AsNoTracking()
                .Include(r => r.Product)
                .Where(r => r.Status == ReorderSuggestionStatus.Open)
                .OrderByDescending(r => r.GeneratedAt)
                .Take(5)
                .ToListAsync();

            model.ReorderSuggestions = reorderSuggestions
                .Select(r => new ReorderSuggestionViewModel
                {
                    ProductName = r.Product.Name,
                    SKU = r.Product.SKU,
                    CurrentStock = r.Product.StockCount,
                    SuggestedQty = r.SuggestedQty,
                    DaysOfStockLeft = r.DaysOfStockLeft
                })
                .ToList();

            return View("~/Views/Dashboard/Index.cshtml", model);
        }
    }
}
