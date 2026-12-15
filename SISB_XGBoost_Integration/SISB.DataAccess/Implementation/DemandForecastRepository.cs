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

            var salesRows = await _dbContext.SaleItems
                .AsNoTracking()
                .Where(i => i.ProductId == productId
                    && i.Sale.SaleDate >= fromDateTime
                    && i.Sale.SaleDate < toDateTime
                    && i.Sale.Status != SaleStatus.Draft
                    && i.Sale.Status != SaleStatus.Voided)
                .GroupBy(i => i.Sale.SaleDate.Date)
                .Select(g => new { Date = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToListAsync(cancellationToken);

            var returnRows = await _dbContext.SaleReturnItems
                .AsNoTracking()
                .Where(i => i.ProductId == productId
                    && i.SaleReturn.ReturnDate >= fromDateTime
                    && i.SaleReturn.ReturnDate < toDateTime)
                .GroupBy(i => i.SaleReturn.ReturnDate.Date)
                .Select(g => new { Date = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToListAsync(cancellationToken);

            var quantityByDate = new Dictionary<DateOnly, decimal>();
            foreach (var row in salesRows)
            {
                var day = DateOnly.FromDateTime(row.Date);
                quantityByDate[day] = quantityByDate.GetValueOrDefault(day) + row.Quantity;
            }

            foreach (var row in returnRows)
            {
                var day = DateOnly.FromDateTime(row.Date);
                quantityByDate[day] = Math.Max(
                    0m,
                    quantityByDate.GetValueOrDefault(day) - row.Quantity);
            }

            var dailySales = new List<DailyDemandRecord>();
            for (var day = fromDate; day < toDateExclusive; day = day.AddDays(1))
            {
                dailySales.Add(new DailyDemandRecord
                {
                    Date = day,
                    Quantity = quantityByDate.GetValueOrDefault(day)
                });
            }

            return new ProductForecastHistoryData
            {
                ProductId = product.ProductId,
                ProductName = product.Name,
                CategoryId = product.CategoryId,
                CategoryName = product.CategoryName,
                CurrentStock = product.StockCount,
                ObservedSalesDays = dailySales.Count(x => x.Quantity > 0),
                DailySales = dailySales
            };
        }
    }
}
