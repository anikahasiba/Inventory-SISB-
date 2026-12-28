using Microsoft.EntityFrameworkCore;
using System.Data;
using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Framework.Time;

namespace SISB.DataAccess.Implementation
{
    public class SaleReturnRepository : ISaleReturnRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public SaleReturnRepository(ApplicationDbContext dbContext) =>
            _dbContext = dbContext;

        public async Task<List<SaleReturn>> GetAllAsync() =>
            await _dbContext.SaleReturns.AsNoTracking()
                .Include(r => r.Sale).ThenInclude(s => s.Customer)
                .Include(r => r.ProcessedByUser)
                .Include(r => r.Items).ThenInclude(i => i.Product)
                .OrderByDescending(r => r.ReturnDate)
                .ToListAsync();

        public async Task<SaleReturn?> GetByIdAsync(int id) =>
            await _dbContext.SaleReturns
                .Include(r => r.Sale).ThenInclude(s => s.Customer)
                .Include(r => r.ProcessedByUser)
                .Include(r => r.Items).ThenInclude(i => i.Product)
                .FirstOrDefaultAsync(r => r.SaleReturnId == id);

        public async Task<Dictionary<int, decimal>> GetReturnedQuantitiesAsync(int saleId) =>
            await _dbContext.SaleReturnItems
                .Where(i => i.SaleItem.SaleId == saleId)
                .GroupBy(i => i.SaleItemId)
                .Select(g => new { SaleItemId = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToDictionaryAsync(x => x.SaleItemId, x => x.Quantity);

        public async Task AddAsync(SaleReturn saleReturn)
        {
            ArgumentNullException.ThrowIfNull(saleReturn);

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                if (string.IsNullOrWhiteSpace(saleReturn.ProcessedBy))
                    throw new InvalidOperationException("The user processing the return could not be identified.");

                var sale = await _dbContext.Sales
                    .Include(s => s.Items).ThenInclude(i => i.Product)
                    .Include(s => s.Customer)
                    .FirstOrDefaultAsync(s => s.SaleId == saleReturn.SaleId);

                if (sale == null)
                    throw new InvalidOperationException("Original invoice was not found.");

                if (sale.Status != SaleStatus.Confirmed &&
                    sale.Status != SaleStatus.PartiallyReturned)
                    throw new InvalidOperationException("Only confirmed invoices can be returned.");

                var requestedLines = saleReturn.Items?.ToList() ?? new List<SaleReturnItem>();
                if (requestedLines.Count == 0)
                    throw new InvalidOperationException("Select at least one item to return.");

                var previouslyReturned = await GetReturnedQuantitiesAsync(sale.SaleId);
                var returnedThisRequest = new Dictionary<int, decimal>();
                var trustedLines = new List<SaleReturnItem>();
                var refundTotal = 0m;
                var globalDiscountRate = sale.Subtotal > 0m
                    ? sale.Discount / sale.Subtotal
                    : 0m;

                foreach (var requested in requestedLines)
                {
                    if (requested.Quantity <= 0m ||
                        requested.Quantity != decimal.Truncate(requested.Quantity))
                        throw new InvalidOperationException("Return quantity must be a positive whole number.");

                    var saleItem = sale.Items.FirstOrDefault(i =>
                        i.SaleItemId == requested.SaleItemId);
                    if (saleItem == null)
                        throw new InvalidOperationException("A selected item does not belong to the original invoice.");

                    var alreadyReturned = previouslyReturned.GetValueOrDefault(saleItem.SaleItemId);
                    var requestedSoFar = returnedThisRequest.GetValueOrDefault(saleItem.SaleItemId);
                    var remaining = saleItem.Quantity - alreadyReturned - requestedSoFar;

                    if (requested.Quantity > remaining)
                        throw new InvalidOperationException(
                            $"Return quantity exceeds the remaining returnable quantity for {saleItem.Product.Name}.");

                    var product = await _dbContext.Products
                        .FirstOrDefaultAsync(p => p.ProductId == saleItem.ProductId);
                    if (product == null)
                        throw new InvalidOperationException("A returned product no longer exists.");

                    var itemDiscountShare = saleItem.Quantity > 0m
                        ? saleItem.Discount * (requested.Quantity / saleItem.Quantity)
                        : 0m;
                    var amountBeforeOrderDiscount =
                        (requested.Quantity * saleItem.UnitPrice) - itemDiscountShare;
                    var refundAmount = Math.Round(
                        amountBeforeOrderDiscount * (1m - globalDiscountRate),
                        2,
                        MidpointRounding.AwayFromZero);

                    if (refundAmount < 0m)
                        throw new InvalidOperationException("Calculated refund amount is invalid.");

                    // Put returned units back into inventory at their original sale-time
                    // cost. For historical sale lines without a cost snapshot, use the
                    // current WAC, then PurchasePrice as the legacy fallback.
                    var currentWac = InventoryCosting.GetEffectiveWac(
                        product.StockCount,
                        product.WAC,
                        product.PurchasePrice);

                    var returnUnitCost = saleItem.UnitCost > 0m
                        ? saleItem.UnitCost
                        : currentWac > 0m
                            ? currentWac
                            : product.PurchasePrice;

                    product.WAC = InventoryCosting.CalculateWeightedAverageCost(
                        product.StockCount,
                        currentWac,
                        requested.Quantity,
                        returnUnitCost,
                        product.PurchasePrice);

                    product.StockCount = checked(product.StockCount + (int)requested.Quantity);
                    returnedThisRequest[saleItem.SaleItemId] = requestedSoFar + requested.Quantity;
                    refundTotal += refundAmount;

                    trustedLines.Add(new SaleReturnItem
                    {
                        SaleItemId = saleItem.SaleItemId,
                        ProductId = saleItem.ProductId,
                        Product = product,
                        SaleItem = saleItem,
                        Quantity = requested.Quantity,
                        UnitPrice = saleItem.UnitPrice,
                        RefundAmount = refundAmount
                    });
                }

                var fullyReturned = sale.Items.All(item =>
                {
                    var totalReturned = previouslyReturned.GetValueOrDefault(item.SaleItemId) +
                        returnedThisRequest.GetValueOrDefault(item.SaleItemId);
                    return totalReturned >= item.Quantity;
                });

                // Reconcile any per-line rounding remainder when the entire invoice is returned.
                if (fullyReturned && refundTotal < sale.Total)
                {
                    var roundingDifference = sale.Total - refundTotal;
                    trustedLines[^1].RefundAmount += roundingDifference;
                    refundTotal = sale.Total;
                }

                if (refundTotal > sale.Total)
                    throw new InvalidOperationException("The calculated refund exceeds the remaining invoice value.");

                var originalDue = Math.Max(0m, sale.Total - sale.PaidAmount);
                var newSaleTotal = Math.Max(0m, sale.Total - refundTotal);
                var newPaidAmount = Math.Max(0m, sale.PaidAmount - refundTotal);
                var newDue = Math.Max(0m, newSaleTotal - newPaidAmount);

                sale.Total = newSaleTotal;
                sale.PaidAmount = Math.Min(newPaidAmount, newSaleTotal);

                if (sale.Customer != null)
                {
                    var dueReduction = Math.Max(0m, originalDue - newDue);
                    if (dueReduction > 0m)
                        sale.Customer.DueBalance = Math.Max(0m, sale.Customer.DueBalance - dueReduction);
                }

                sale.Status = fullyReturned
                    ? SaleStatus.Returned
                    : SaleStatus.PartiallyReturned;

                saleReturn.ReturnNo = $"RET-{BangladeshTime.Now:yyyyMMddHHmmssfff}";
                saleReturn.ReturnDate = DateTime.UtcNow;
                saleReturn.TotalAmount = refundTotal;
                saleReturn.Items = trustedLines;

                await _dbContext.SaleReturns.AddAsync(saleReturn);
                await _dbContext.SaveChangesAsync();

                foreach (var line in trustedLines)
                {
                    _dbContext.StockMovements.Add(new StockMovement
                    {
                        ProductId = line.ProductId,
                        Type = StockMovementType.Return,
                        Quantity = line.Quantity,
                        ReferenceType = "SaleReturn",
                        ReferenceId = saleReturn.SaleReturnId,
                        Reason = $"Returned against invoice {sale.InvoiceNo} ({saleReturn.ReturnNo})",
                        CreatedBy = saleReturn.ProcessedBy,
                        CreatedAt = saleReturn.ReturnDate
                    });
                }

                await _dbContext.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public Task UpdateAsync(SaleReturn saleReturn) =>
            throw new InvalidOperationException("Posted sale returns are immutable.");

        public Task DeleteAsync(int id) =>
            throw new InvalidOperationException("Posted sale returns are immutable.");
    }
}