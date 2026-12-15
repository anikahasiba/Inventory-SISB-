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
            IReadOnlyDictionary<int, int> categoryFamilyCodes,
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

            // A Kaggle family can be mapped from one or more SISB categories.
            // Aggregate all SISB categories sharing the current product's family code.
            var familyCategoryIds = categoryFamilyCodes.TryGetValue(product.CategoryId, out var familyCode)
                ? categoryFamilyCodes
                    .Where(x => x.Value == familyCode)
                    .Select(x => x.Key)
                    .Append(product.CategoryId)
                    .Distinct()
                    .ToArray()
                : new[] { product.CategoryId };

            var fromDateTime = fromDate.ToDateTime(TimeOnly.MinValue);
            var toDateTime = toDateExclusive.ToDateTime(TimeOnly.MinValue);

            // The trained target is store x product-family demand, not a single SKU.
            // Feed the aggregate for the mapped family, then allocate that forecast
            // to an individual SKU by its share of the mapped-family sales history.
            var familySalesRows = await _dbContext.SaleItems
                .AsNoTracking()
                .Where(i => familyCategoryIds.Contains(i.Product.CategoryId)
                    && i.Sale.SaleDate >= fromDateTime
                    && i.Sale.SaleDate < toDateTime
                    && i.Sale.Status != SaleStatus.Draft
                    && i.Sale.Status != SaleStatus.Voided)
                .GroupBy(i => i.Sale.SaleDate.Date)
                .Select(g => new { Date = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToListAsync(cancellationToken);

            var familyReturnRows = await _dbContext.SaleReturnItems
                .AsNoTracking()
                .Where(i => familyCategoryIds.Contains(i.Product.CategoryId)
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

            var familyByDate = BuildNetDailyQuantities(
                familySalesRows.Select(x => (x.Date, x.Quantity)),
                familyReturnRows.Select(x => (x.Date, x.Quantity)));

            var productByDate = BuildNetDailyQuantities(
                productSalesRows.Select(x => (x.Date, x.Quantity)),
                productReturnRows.Select(x => (x.Date, x.Quantity)));

            var familyDailySales = BuildDailySeries(fromDate, toDateExclusive, familyByDate);
            var dailySales = BuildDailySeries(fromDate, toDateExclusive, productByDate);

            var familyTotal = familyDailySales.Sum(x => x.Quantity);
            var productTotal = dailySales.Sum(x => x.Quantity);
            var productShare = familyTotal > 0m
                ? Math.Clamp(productTotal / familyTotal, 0m, 1m)
                : 0m;

            return new ProductForecastHistoryData
            {
                ProductId = product.ProductId,
                ProductName = product.Name,
                CategoryId = product.CategoryId,
                CategoryName = product.CategoryName,
                CurrentStock = product.StockCount,
                ObservedSalesDays = dailySales.Count(x => x.Quantity > 0m),
                ProductSalesShareOfFamily = productShare,
                DailySales = dailySales,
                FamilyDailySales = familyDailySales
            };
        }

        private static Dictionary<DateOnly, decimal> BuildNetDailyQuantities(
            IEnumerable<(DateTime Date, decimal Quantity)> salesRows,
            IEnumerable<(DateTime Date, decimal Quantity)> returnRows)
        {
            var quantities = new Dictionary<DateOnly, decimal>();

            foreach (var row in salesRows)
            {
                var day = DateOnly.FromDateTime(row.Date);
                quantities[day] = quantities.GetValueOrDefault(day) + row.Quantity;
            }

            foreach (var row in returnRows)
            {
                var day = DateOnly.FromDateTime(row.Date);
                quantities[day] = Math.Max(0m, quantities.GetValueOrDefault(day) - row.Quantity);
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
