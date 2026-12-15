using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Entities.Forecasting;

namespace SISB.DataAccess.Implementation
{
    public sealed class DemandForecastRepository : IDemandForecastRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public DemandForecastRepository(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<ProductForecastHistoryData?> GetProductHistoryAsync(
            int productId,
            DateOnly fromDate,
            DateOnly toDateExclusive,
            CancellationToken cancellationToken = default)
        {
            if (toDateExclusive <= fromDate)
                throw new ArgumentException("toDateExclusive must be later than fromDate.");

            var product = await _dbContext.Products
                .AsNoTracking()
                .Where(p => p.ProductId == productId && p.IsActive)
                .Select(p => new
                {
                    p.ProductId,
                    p.Name,
                    p.CategoryId,
                    CategoryName = p.Category.Name,
                    p.StockCount
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (product == null)
                return null;

            var fromDateTime = fromDate.ToDateTime(TimeOnly.MinValue);
            var toDateTime = toDateExclusive.ToDateTime(TimeOnly.MinValue);

            // The Kaggle model was trained on store x product-family totals.
            // Feed the mapped SISB category total to XGBoost, then allocate that
            // forecast to an individual SKU using its recent share of category sales.
            var categorySalesRows = await _dbContext.SaleItems
                .AsNoTracking()
                .Where(i => i.Product.CategoryId == product.CategoryId
                    && i.Sale.SaleDate >= fromDateTime
                    && i.Sale.SaleDate < toDateTime
                    && i.Sale.Status != SaleStatus.Draft
                    && i.Sale.Status != SaleStatus.Voided)
                .GroupBy(i => i.Sale.SaleDate.Date)
                .Select(g => new { Date = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToListAsync(cancellationToken);

            var categoryReturnRows = await _dbContext.SaleReturnItems
                .AsNoTracking()
                .Where(i => i.Product.CategoryId == product.CategoryId
                    && i.SaleReturn.ReturnDate >= fromDateTime
                    && i.SaleReturn.ReturnDate < toDateTime)
                .GroupBy(i => i.SaleReturn.ReturnDate.Date)
                .Select(g => new { Date = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToListAsync(cancellationToken);

            var productSalesRows = await _dbContext.SaleItems
                .AsNoTracking()
                .Where(i => i.ProductId == productId
                    && i.Sale.SaleDate >= fromDateTime
                    && i.Sale.SaleDate < toDateTime
                    && i.Sale.Status != SaleStatus.Draft
                    && i.Sale.Status != SaleStatus.Voided)
                .GroupBy(i => i.Sale.SaleDate.Date)
                .Select(g => new { Date = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToListAsync(cancellationToken);

            var productReturnRows = await _dbContext.SaleReturnItems
                .AsNoTracking()
                .Where(i => i.ProductId == productId
                    && i.SaleReturn.ReturnDate >= fromDateTime
                    && i.SaleReturn.ReturnDate < toDateTime)
                .GroupBy(i => i.SaleReturn.ReturnDate.Date)
                .Select(g => new { Date = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToListAsync(cancellationToken);

            var categoryByDate = BuildNetDailyQuantities(categorySalesRows, categoryReturnRows);
            var productByDate = BuildNetDailyQuantities(productSalesRows, productReturnRows);

            var categoryDailySales = BuildDailySeries(fromDate, toDateExclusive, categoryByDate);
            var dailySales = BuildDailySeries(fromDate, toDateExclusive, productByDate);

            var categoryTotal = categoryDailySales.Sum(x => x.Quantity);
            var productTotal = dailySales.Sum(x => x.Quantity);
            var productSalesShare = categoryTotal > 0m
                ? Math.Clamp(productTotal / categoryTotal, 0m, 1m)
                : 0m;

            return new ProductForecastHistoryData
            {
                ProductId = product.ProductId,
                ProductName = product.Name,
                CategoryId = product.CategoryId,
                CategoryName = product.CategoryName,
                CurrentStock = product.StockCount,
                ObservedSalesDays = dailySales.Count(x => x.Quantity > 0m),
                ProductSalesShare = productSalesShare,
                DailySales = dailySales,
                CategoryDailySales = categoryDailySales
            };
        }

        private static Dictionary<DateOnly, decimal> BuildNetDailyQuantities<TSale, TReturn>(
            IEnumerable<TSale> salesRows,
            IEnumerable<TReturn> returnRows)
            where TSale : notnull
            where TReturn : notnull
        {
            var quantities = new Dictionary<DateOnly, decimal>();

            foreach (var row in salesRows)
            {
                var date = (DateTime)row.GetType().GetProperty("Date")!.GetValue(row)!;
                var quantity = (decimal)row.GetType().GetProperty("Quantity")!.GetValue(row)!;
                var day = DateOnly.FromDateTime(date);
                quantities[day] = quantities.GetValueOrDefault(day) + quantity;
            }

            foreach (var row in returnRows)
            {
                var date = (DateTime)row.GetType().GetProperty("Date")!.GetValue(row)!;
                var quantity = (decimal)row.GetType().GetProperty("Quantity")!.GetValue(row)!;
                var day = DateOnly.FromDateTime(date);
                quantities[day] = Math.Max(0m, quantities.GetValueOrDefault(day) - quantity);
            }

            return quantities;
        }

        private static List<DailyDemandRecord> BuildDailySeries(
            DateOnly fromDate,
            DateOnly toDateExclusive,
            IReadOnlyDictionary<DateOnly, decimal> quantities)
        {
            var result = new List<DailyDemandRecord>();

            for (var day = fromDate; day < toDateExclusive; day = day.AddDays(1))
            {
                result.Add(new DailyDemandRecord
                {
                    Date = day,
                    Quantity = quantities.GetValueOrDefault(day)
                });
            }

            return result;
        }
    }
}
