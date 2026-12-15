using System.Data;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Entities.Forecasting;

namespace SISB.DataAccess.Implementation
{
    public sealed class SmartReorderRepository : ISmartReorderRepository
    {
        private readonly ApplicationDbContext _db;

        public SmartReorderRepository(ApplicationDbContext db) => _db = db;

        public async Task<List<SmartReorderProductState>> GetActiveProductsAsync(
            CancellationToken cancellationToken = default)
        {
            var products = await _db.Products.AsNoTracking()
                .Where(p => p.IsActive)
                .OrderBy(p => p.Name)
                .Select(p => new SmartReorderProductState
                {
                    ProductId = p.ProductId,
                    ProductName = p.Name,
                    SKU = p.SKU,
                    Unit = p.Unit,
                    CategoryId = p.CategoryId,
                    CategoryName = p.Category.Name,
                    CurrentStock = p.StockCount,
                    PurchasePrice = p.PurchasePrice > 0 ? p.PurchasePrice : p.WAC,
                    PreferredSupplierId = p.PreferredSupplierId,
                    SupplierName = p.PreferredSupplier == null ? null : p.PreferredSupplier.Name,
                    SupplierLeadTimeDays = p.PreferredSupplier == null ? 0 : p.PreferredSupplier.LeadTimeDays
                })
                .ToListAsync(cancellationToken);

            if (products.Count == 0)
                return products;

            var ids = products.Select(p => p.ProductId).ToArray();
            var incoming = await _db.PurchaseOrderItems.AsNoTracking()
                .Where(i => ids.Contains(i.ProductId) &&
                    (i.PurchaseOrder.Status == PurchaseOrderStatus.Approved ||
                     i.PurchaseOrder.Status == PurchaseOrderStatus.PartiallyReceived))
                .GroupBy(i => i.ProductId)
                .Select(g => new
                {
                    ProductId = g.Key,
                    Quantity = g.Sum(i => i.QtyOrdered > i.QtyReceived
                        ? i.QtyOrdered - i.QtyReceived : 0m)
                })
                .ToDictionaryAsync(x => x.ProductId, x => x.Quantity, cancellationToken);

            foreach (var product in products)
                product.IncomingQuantity = incoming.GetValueOrDefault(product.ProductId);

            return products;
        }

        public async Task<List<SmartReorderDashboardItem>> GetDashboardItemsAsync(
            CancellationToken cancellationToken = default)
        {
            var suggestions = await _db.ReorderSuggestions.AsNoTracking()
                .Include(x => x.Product)
                    .ThenInclude(x => x.PreferredSupplier)
                .Include(x => x.Supplier)
                .OrderBy(x => x.Status)
                .ThenBy(x => x.DaysOfStockLeft)
                .ThenByDescending(x => x.GeneratedAt)
                .ToListAsync(cancellationToken);

            if (suggestions.Count == 0)
                return new List<SmartReorderDashboardItem>();

            var productIds = suggestions.Select(x => x.ProductId).Distinct().ToArray();

            var incoming = await _db.PurchaseOrderItems.AsNoTracking()
                .Where(i => productIds.Contains(i.ProductId) &&
                    (i.PurchaseOrder.Status == PurchaseOrderStatus.Approved ||
                     i.PurchaseOrder.Status == PurchaseOrderStatus.PartiallyReceived))
                .GroupBy(i => i.ProductId)
                .Select(g => new
                {
                    ProductId = g.Key,
                    Quantity = g.Sum(i => i.QtyOrdered > i.QtyReceived
                        ? i.QtyOrdered - i.QtyReceived : 0m)
                })
                .ToDictionaryAsync(x => x.ProductId, x => x.Quantity, cancellationToken);

            var forecasts = await _db.ForecastResults.AsNoTracking()
                .Where(f => productIds.Contains(f.ProductId) && f.Method == ForecastMethod.XGBoost)
                .OrderByDescending(f => f.GeneratedAt)
                .ThenByDescending(f => f.Horizon)
                .ToListAsync(cancellationToken);

            var latestForecasts = forecasts
                .GroupBy(f => f.ProductId)
                .ToDictionary(g => g.Key, g => g.Take(7).ToList());

            return suggestions.Select(s =>
            {
                var rows = latestForecasts.GetValueOrDefault(s.ProductId) ?? new List<ForecastResult>();
                var purchasePrice = s.Product.PurchasePrice > 0 ? s.Product.PurchasePrice : s.Product.WAC;

                return new SmartReorderDashboardItem
                {
                    ReorderSuggestionId = s.ReorderSuggestionId,
                    ProductId = s.ProductId,
                    ProductName = s.Product.Name,
                    SKU = s.Product.SKU,
                    Unit = s.Product.Unit,
                    CurrentStock = s.Product.StockCount,
                    IncomingQuantity = incoming.GetValueOrDefault(s.ProductId),
                    ForecastNext7Days = rows.Sum(x => x.PredictedQty),
                    SuggestedQty = s.SuggestedQty,
                    ReorderPoint = s.ROP,
                    DaysOfStockLeft = s.DaysOfStockLeft,
                    PurchasePrice = purchasePrice,
                    EstimatedCost = decimal.Round(s.SuggestedQty * purchasePrice, 2),
                    SupplierId = s.SupplierId,
                    SupplierName = s.Supplier?.Name ?? s.Product.PreferredSupplier?.Name ?? "Supplier not assigned",
                    Confidence = rows.FirstOrDefault()?.Confidence ?? ConfidenceLevel.Low,
                    Status = s.Status,
                    GeneratedAt = s.GeneratedAt,
                    IsAutoGenerated = s.IsAutoGenerated
                };
            }).ToList();
        }

        public async Task<bool> UpsertAutoSuggestionAsync(
            ReorderSuggestion suggestion,
            CancellationToken cancellationToken = default)
        {
            var existing = await _db.ReorderSuggestions
                .FirstOrDefaultAsync(x => x.ProductId == suggestion.ProductId &&
                    x.IsAutoGenerated && x.Status == ReorderSuggestionStatus.Open,
                    cancellationToken);

            if (existing == null)
            {
                var lastAuto = await _db.ReorderSuggestions
                    .Where(x => x.ProductId == suggestion.ProductId && x.IsAutoGenerated)
                    .OrderByDescending(x => x.GeneratedAt)
                    .FirstOrDefaultAsync(cancellationToken);

                if (lastAuto?.Status == ReorderSuggestionStatus.Dismissed &&
                    lastAuto.GeneratedAt >= DateTime.UtcNow.AddHours(-24))
                    return false;

                await _db.ReorderSuggestions.AddAsync(suggestion, cancellationToken);
            }
            else
            {
                existing.SupplierId = suggestion.SupplierId;
                existing.SuggestedQty = suggestion.SuggestedQty;
                existing.ROP = suggestion.ROP;
                existing.DaysOfStockLeft = suggestion.DaysOfStockLeft;
                existing.GeneratedAt = suggestion.GeneratedAt;
            }

            await _db.SaveChangesAsync(cancellationToken);
            return true;
        }

        public async Task<bool> RemoveOpenAutoSuggestionAsync(
            int productId,
            CancellationToken cancellationToken = default)
        {
            var existing = await _db.ReorderSuggestions.FirstOrDefaultAsync(
                x => x.ProductId == productId && x.IsAutoGenerated &&
                     x.Status == ReorderSuggestionStatus.Open,
                cancellationToken);

            if (existing == null)
                return false;

            _db.ReorderSuggestions.Remove(existing);
            await _db.SaveChangesAsync(cancellationToken);
            return true;
        }

        public async Task<bool> DismissSuggestionAsync(
            int suggestionId,
            CancellationToken cancellationToken = default)
        {
            var suggestion = await _db.ReorderSuggestions
                .FirstOrDefaultAsync(x => x.ReorderSuggestionId == suggestionId, cancellationToken);

            if (suggestion == null || suggestion.Status != ReorderSuggestionStatus.Open)
                return false;

            suggestion.Status = ReorderSuggestionStatus.Dismissed;
            await _db.SaveChangesAsync(cancellationToken);
            return true;
        }

        public async Task<SmartReorderDraftResult> CreateDraftPurchaseOrdersAsync(
            IReadOnlyCollection<int> suggestionIds,
            string createdBy,
            CancellationToken cancellationToken = default)
        {
            var ids = suggestionIds.Where(x => x > 0).Distinct().ToArray();
            if (ids.Length == 0)
                throw new InvalidOperationException("Select at least one open reorder suggestion.");
            if (string.IsNullOrWhiteSpace(createdBy))
                throw new InvalidOperationException("The signed-in user could not be identified.");

            await using var transaction = await _db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var suggestions = await _db.ReorderSuggestions
                .Include(x => x.Product)
                .Include(x => x.Supplier)
                .Where(x => ids.Contains(x.ReorderSuggestionId) &&
                            x.Status == ReorderSuggestionStatus.Open)
                .ToListAsync(cancellationToken);

            if (suggestions.Count != ids.Length)
                throw new InvalidOperationException(
                    "One or more selected suggestions are no longer open. Refresh the page and try again.");

            if (suggestions.Any(x => !x.SupplierId.HasValue || x.Supplier == null || !x.Supplier.IsActive))
                throw new InvalidOperationException(
                    "Every selected product must have an active preferred supplier before creating a draft purchase order.");

            var result = new SmartReorderDraftResult();

            foreach (var group in suggestions.GroupBy(x => x.SupplierId!.Value))
            {
                var supplier = group.First().Supplier!;
                var poNumber = $"PO-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
                var expectedDate = DateOnly.FromDateTime(
                    DateTime.UtcNow.Date.AddDays(Math.Max(1, supplier.LeadTimeDays)));

                var items = group.Select(s =>
                {
                    var unitCost = s.Product.PurchasePrice > 0
                        ? s.Product.PurchasePrice : s.Product.WAC;

                    return new PurchaseOrderItem
                    {
                        ProductId = s.ProductId,
                        QtyOrdered = s.SuggestedQty,
                        QtyReceived = 0m,
                        UnitCost = unitCost
                    };
                }).ToList();

                var order = new PurchaseOrder
                {
                    PoNumber = poNumber,
                    SupplierId = supplier.SupplierId,
                    Status = PurchaseOrderStatus.Draft,
                    OrderDate = DateTime.UtcNow,
                    ExpectedDate = expectedDate,
                    CreatedBy = createdBy,
                    TotalAmount = items.Sum(x => x.QtyOrdered * x.UnitCost),
                    Items = items
                };

                await _db.PurchaseOrders.AddAsync(order, cancellationToken);
                result.PurchaseOrderNumbers.Add(poNumber);
                result.ItemsCreated += items.Count;
            }

            foreach (var suggestion in suggestions)
                suggestion.Status = ReorderSuggestionStatus.Converted;

            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            result.OrdersCreated = result.PurchaseOrderNumbers.Count;
            return result;
        }
    }
}
