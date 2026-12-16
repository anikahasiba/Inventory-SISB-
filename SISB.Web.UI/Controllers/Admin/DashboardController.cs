
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Web.UI.ViewModels.Dashboard;

namespace SISB.Web.UI.Controllers.Admin
{
[Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager")]
    public class DashboardController : Controller
    {
        private readonly ApplicationDbContext _context;

        // Bangladesh time is UTC+6.
        private static readonly TimeSpan BangladeshOffset =
            TimeSpan.FromHours(6);

        public DashboardController(ApplicationDbContext context)
        {
            _context = context;
        }

        // =========================================
        // DASHBOARD
        // =========================================

        public async Task<IActionResult> Index(string period = "30days")
        {
            period = NormalizePeriod(period);

            var today = DateTime.UtcNow
                .Add(BangladeshOffset)
                .Date;

            var tomorrow = today.AddDays(1);

            // Convert Bangladesh local day boundaries to UTC
            // because SaleDate is stored using DateTime.UtcNow.
            var todayStartUtc = ToUtc(today);
            var tomorrowStartUtc = ToUtc(tomorrow);

            var model = new DashboardViewModel();

            ViewBag.SelectedPeriod = period;

            // =====================================
            // 1. PRODUCT / INVENTORY SUMMARY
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
            // 2. TODAY'S SALES AND PROFIT
            // =====================================

            var todaySales = await _context.Sales
                .AsNoTracking()
                .Include(s => s.Items)
                .Where(s =>
                    s.SaleDate >= todayStartUtc &&
                    s.SaleDate < tomorrowStartUtc &&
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
            // 3. STOCK ALERTS
            // =====================================

            model.ExpiringSoonCount = await _context.Alerts
                .AsNoTracking()
                .CountAsync(a => a.Type == AlertType.Expiry);

            model.DeadStockCount = await _context.Alerts
                .AsNoTracking()
                .CountAsync(a => a.Type == AlertType.DeadStock);

            // =====================================
            // 4. INITIAL SALES CHART DATA
            // =====================================

            var chartData = await BuildSalesChartDataAsync(period);

            model.SalesChartLabels = chartData.Labels;
            model.SalesChartValues = chartData.Values;

            // =====================================
            // 5. TOP 5 SELLING PRODUCTS
            // Last 30 Bangladesh calendar days
            // =====================================

            var topProductsStartLocal = today.AddDays(-29);

            var topProductsStartUtc = ToUtc(topProductsStartLocal);

            var soldItems = await _context.SaleItems
                .AsNoTracking()
                .Where(i =>
                    i.Sale.SaleDate >= topProductsStartUtc &&
                    i.Sale.SaleDate < tomorrowStartUtc &&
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
            // 6. RECENT SALES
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

                    // Display UTC timestamps in Bangladesh time.
                    SaleDate = s.SaleDate.Add(BangladeshOffset),

                    PaymentStatus = s.PaidAmount >= s.Total
                        ? "Paid"
                        : "Due"
                })
                .ToList();

            // =====================================
            // 7. AI SMART REORDER
            // =====================================

            var reorderSuggestions = await _context.ReorderSuggestions
                .AsNoTracking()
                .Include(r => r.Product)
                .Where(r =>
                    r.Status == ReorderSuggestionStatus.Open)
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

        // =========================================
        // AJAX SALES CHART ENDPOINT
        // =========================================

        [HttpGet]
        public async Task<IActionResult> GetSalesChart(string period = "30days")
        {
            period = NormalizePeriod(period);

            var chartData = await BuildSalesChartDataAsync(period);

            return Json(new
            {
                labels = chartData.Labels,
                values = chartData.Values
            });
        }

        // =========================================
        // BUILD CHART DATA FROM DATABASE
        // =========================================

        private async Task<(List<string> Labels, List<decimal> Values)>
            BuildSalesChartDataAsync(string period)
        {
            var today = DateTime.UtcNow
                .Add(BangladeshOffset)
                .Date;

            DateTime startLocal;

            switch (period)
            {
                case "7days":
                    startLocal = today.AddDays(-6);
                    break;

                case "90days":
                    startLocal = today.AddDays(-89);
                    break;

                case "12months":
                    startLocal = new DateTime(
                        today.Year,
                        today.Month,
                        1
                    ).AddMonths(-11);
                    break;

                default:
                    startLocal = today.AddDays(-29);
                    break;
            }

            var endLocal = today.AddDays(1);

            var startUtc = ToUtc(startLocal);
            var endUtc = ToUtc(endLocal);

            // Fetch only confirmed sales in the requested period.
            var sales = await _context.Sales
                .AsNoTracking()
                .Where(s =>
                    s.SaleDate >= startUtc &&
                    s.SaleDate < endUtc &&
                    s.Status == SaleStatus.Confirmed)
                .Select(s => new
                {
                    s.SaleDate,
                    s.Total
                })
                .ToListAsync();

            var labels = new List<string>();
            var values = new List<decimal>();

            // =====================================
            // LAST 12 MONTHS
            // =====================================

            if (period == "12months")
            {
                var salesByMonth = sales
                    .GroupBy(s =>
                    {
                        var localDate = s.SaleDate.Add(BangladeshOffset);

                        return new
                        {
                            localDate.Year,
                            localDate.Month
                        };
                    })
                    .ToDictionary(
                        g => (g.Key.Year, g.Key.Month),
                        g => g.Sum(s => s.Total)
                    );

                for (int i = 0; i < 12; i++)
                {
                    var month = startLocal.AddMonths(i);

                    labels.Add(month.ToString("MMM yyyy"));

                    values.Add(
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
                // =================================
                // 7 / 30 / 90 DAYS
                // =================================

                var salesByDate = sales
                    .GroupBy(s =>
                        s.SaleDate.Add(BangladeshOffset).Date)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Sum(s => s.Total)
                    );

                int totalDays = period switch
                {
                    "7days" => 7,
                    "90days" => 90,
                    _ => 30
                };

                for (int i = 0; i < totalDays; i++)
                {
                    var date = startLocal.AddDays(i);

                    labels.Add(date.ToString("dd MMM"));

                    values.Add(
                        salesByDate.TryGetValue(
                            date.Date,
                            out var amount)
                                ? amount
                                : 0
                    );
                }
            }

            return (labels, values);
        }

        // =========================================
        // VALIDATE PERIOD
        // =========================================

        private static string NormalizePeriod(string? period)
        {
            return period switch
            {
                "7days" => "7days",
                "30days" => "30days",
                "90days" => "90days",
                "12months" => "12months",
                _ => "30days"
            };
        }

        // Convert Bangladesh local date/time to UTC.
        private static DateTime ToUtc(DateTime bangladeshDateTime)
        {
            return DateTime.SpecifyKind(
                bangladeshDateTime.Subtract(BangladeshOffset),
                DateTimeKind.Utc
            );
        }
    }
}
