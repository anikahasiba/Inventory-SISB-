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
                .Include(r => r.RequestedByUser)
                .Include(r => r.ProcessedByUser)
                .Include(r => r.Items).ThenInclude(i => i.Product)
                .OrderByDescending(r => r.RequestedAt)
                .ToListAsync();

        public async Task<SaleReturn?> GetByIdAsync(int id) =>
            await _dbContext.SaleReturns.AsNoTracking()
                .Include(r => r.Sale).ThenInclude(s => s.Customer)
                .Include(r => r.RequestedByUser)
                .Include(r => r.ProcessedByUser)
                .Include(r => r.Items).ThenInclude(i => i.Product)
                .FirstOrDefaultAsync(r => r.SaleReturnId == id);

        // Only approved returns reduce the quantity that remains returnable.
        public async Task<Dictionary<int, decimal>> GetReturnedQuantitiesAsync(int saleId) =>
            await _dbContext.SaleReturnItems
                .Where(i => i.SaleItem.SaleId == saleId &&
                            i.SaleReturn.Status == SaleReturnStatus.Approved)
                .GroupBy(i => i.SaleItemId)
                .Select(g => new { SaleItemId = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToDictionaryAsync(x => x.SaleItemId, x => x.Quantity);

        // Pending requests reserve quantity so staff cannot submit overlapping requests.
        public async Task<Dictionary<int, decimal>> GetReservedReturnQuantitiesAsync(int saleId) =>
            await _dbContext.SaleReturnItems
                .Where(i => i.SaleItem.SaleId == saleId &&
                            i.SaleReturn.Status != SaleReturnStatus.Rejected)
                .GroupBy(i => i.SaleItemId)
                .Select(g => new { SaleItemId = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToDictionaryAsync(x => x.SaleItemId, x => x.Quantity);

        public async Task AddAsync(SaleReturn saleReturn)
        {
            ArgumentNullException.ThrowIfNull(saleReturn);

            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                if (string.IsNullOrWhiteSpace(saleReturn.RequestedBy))
                    throw new InvalidOperationException("The requesting Sales Staff account could not be identified.");

                var reason = saleReturn.Reason?.Trim();
                if (string.IsNullOrWhiteSpace(reason) || reason.Length < 10 || reason.Length > 500)
                    throw new InvalidOperationException("Enter a valid return reason (10 to 500 characters).");

                var sale = await _dbContext.Sales
                    .Include(s => s.Items).ThenInclude(i => i.Product)
                    .FirstOrDefaultAsync(s => s.SaleId == saleReturn.SaleId);

                if (sale == null)
                    throw new InvalidOperationException("Original invoice was not found.");

                if (sale.Status != SaleStatus.Confirmed &&
                    sale.Status != SaleStatus.PartiallyReturned)
                    throw new InvalidOperationException("Only confirmed invoices with returnable items can be requested for return.");

                var requestedLines = saleReturn.Items?.ToList() ?? new List<SaleReturnItem>();
                if (requestedLines.Count == 0)
                    throw new InvalidOperationException("Select at least one item to request for return.");

                var reserved = await GetReservedReturnQuantitiesAsync(sale.SaleId);
                var requestedThisSubmission = new Dictionary<int, decimal>();
                var trustedLines = new List<SaleReturnItem>();

                foreach (var requested in requestedLines)
                {
                    if (requested.Quantity <= 0m ||
                        requested.Quantity != decimal.Truncate(requested.Quantity))
                    {
                        throw new InvalidOperationException("Return quantity must be a positive whole number.");
                    }

                    var saleItem = sale.Items.FirstOrDefault(i => i.SaleItemId == requested.SaleItemId);
                    if (saleItem == null)
                        throw new InvalidOperationException("A selected item does not belong to the original invoice.");

                    var alreadyReserved = reserved.GetValueOrDefault(saleItem.SaleItemId);
                    var requestedSoFar = requestedThisSubmission.GetValueOrDefault(saleItem.SaleItemId);
                    var remaining = saleItem.Quantity - alreadyReserved - requestedSoFar;

                    if (requested.Quantity > remaining)
                        throw new InvalidOperationException(
                            $"Return quantity exceeds the available quantity for {saleItem.Product.Name}. A pending request may already reserve some units.");

                    requestedThisSubmission[saleItem.SaleItemId] = requestedSoFar + requested.Quantity;
                    trustedLines.Add(new SaleReturnItem
                    {
                        SaleItemId = saleItem.SaleItemId,
                        ProductId = saleItem.ProductId,
                        ProductBatchId = saleItem.ProductBatchId,
                        Quantity = requested.Quantity,
                        UnitPrice = saleItem.UnitPrice,
                        RefundAmount = 0m
                    });
                }

                var now = DateTime.UtcNow;
                saleReturn.ReturnNo = $"RET-{BangladeshTime.Now:yyyyMMddHHmmssfff}";
                saleReturn.RequestedAt = now;
                saleReturn.ReturnDate = now;
                saleReturn.ProcessedBy = null;
                saleReturn.ProcessedAt = null;
                saleReturn.RejectionReason = null;
                saleReturn.Reason = reason;
                saleReturn.Status = SaleReturnStatus.Pending;
                saleReturn.TotalAmount = 0m;
                saleReturn.Items = trustedLines;

                await _dbContext.SaleReturns.AddAsync(saleReturn);
                await _dbContext.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task ApproveAsync(int id, string managerId)
        {
            if (string.IsNullOrWhiteSpace(managerId))
                throw new InvalidOperationException("The Manager account could not be identified.");

            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                var request = await _dbContext.SaleReturns
                    .Include(r => r.Sale).ThenInclude(s => s.Items).ThenInclude(i => i.Product)
                    .Include(r => r.Sale).ThenInclude(s => s.Customer)
                    .Include(r => r.Items).ThenInclude(i => i.Product)
                    .FirstOrDefaultAsync(r => r.SaleReturnId == id);

                if (request == null)
                    throw new InvalidOperationException("Sales return request was not found.");

                if (request.Status != SaleReturnStatus.Pending)
                    throw new InvalidOperationException("Only pending return requests can be approved.");

                var sale = request.Sale;
                if (sale.Status != SaleStatus.Confirmed &&
                    sale.Status != SaleStatus.PartiallyReturned)
                    throw new InvalidOperationException("The original invoice is no longer eligible for a return.");

                var approvedQuantities = await _dbContext.SaleReturnItems
                    .Where(i => i.SaleItem.SaleId == sale.SaleId &&
                                i.SaleReturn.Status == SaleReturnStatus.Approved)
                    .GroupBy(i => i.SaleItemId)
                    .Select(g => new { SaleItemId = g.Key, Quantity = g.Sum(i => i.Quantity) })
                    .ToDictionaryAsync(x => x.SaleItemId, x => x.Quantity);

                var returnedThisApproval = new Dictionary<int, decimal>();
                var refundTotal = 0m;
                var globalDiscountRate = sale.Subtotal > 0m
                    ? sale.Discount / sale.Subtotal
                    : 0m;

                foreach (var requested in request.Items)
                {
                    var saleItem = sale.Items.FirstOrDefault(i => i.SaleItemId == requested.SaleItemId);
                    if (saleItem == null)
                        throw new InvalidOperationException("A requested item no longer belongs to the original invoice.");

                    var alreadyApproved = approvedQuantities.GetValueOrDefault(saleItem.SaleItemId);
                    var approvedSoFar = returnedThisApproval.GetValueOrDefault(saleItem.SaleItemId);
                    var remaining = saleItem.Quantity - alreadyApproved - approvedSoFar;

                    if (requested.Quantity <= 0m ||
                        requested.Quantity != decimal.Truncate(requested.Quantity) ||
                        requested.Quantity > remaining)
                    {
                        throw new InvalidOperationException(
                            $"The requested quantity for {saleItem.Product.Name} is no longer available. Review other approved returns.");
                    }

                    var product = saleItem.Product;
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

                    // Restore approved units at their original sale-time weighted-average cost.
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
                    returnedThisApproval[saleItem.SaleItemId] = approvedSoFar + requested.Quantity;

                    requested.ProductId = saleItem.ProductId;
                    requested.ProductBatchId = saleItem.ProductBatchId;
                    requested.Product = product;
                    requested.SaleItem = saleItem;
                    requested.UnitPrice = saleItem.UnitPrice;
                    requested.RefundAmount = refundAmount;
                    refundTotal += refundAmount;
                }

                var fullyReturned = sale.Items.All(item =>
                {
                    var totalReturned = approvedQuantities.GetValueOrDefault(item.SaleItemId) +
                        returnedThisApproval.GetValueOrDefault(item.SaleItemId);
                    return totalReturned >= item.Quantity;
                });

                // Reconcile any per-line rounding remainder when the entire invoice is returned.
                if (fullyReturned && refundTotal < sale.Total)
                {
                    var roundingDifference = sale.Total - refundTotal;
                    request.Items.Last().RefundAmount += roundingDifference;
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

                var now = DateTime.UtcNow;
                request.Status = SaleReturnStatus.Approved;
                request.ProcessedBy = managerId;
                request.ProcessedAt = now;
                request.ReturnDate = now;
                request.TotalAmount = refundTotal;

                await _dbContext.SaveChangesAsync();

                foreach (var line in request.Items)
                {
                    _dbContext.StockMovements.Add(new StockMovement
                    {
                        ProductId = line.ProductId,
                        ProductBatchId = line.ProductBatchId,
                        Type = StockMovementType.Return,
                        Quantity = line.Quantity,
                        ReferenceType = "SaleReturn",
                        ReferenceId = request.SaleReturnId,
                        Reason = $"Manager approved return {request.ReturnNo} for invoice {sale.InvoiceNo}",
                        CreatedBy = managerId,
                        CreatedAt = now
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

        public async Task RejectAsync(int id, string managerId, string rejectionReason)
        {
            if (string.IsNullOrWhiteSpace(managerId))
                throw new InvalidOperationException("The Manager account could not be identified.");

            var reason = rejectionReason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length < 5 || reason.Length > 500)
                throw new InvalidOperationException("Enter a rejection reason (5 to 500 characters).");

            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                var request = await _dbContext.SaleReturns
                    .FirstOrDefaultAsync(r => r.SaleReturnId == id);

                if (request == null)
                    throw new InvalidOperationException("Sales return request was not found.");

                if (request.Status != SaleReturnStatus.Pending)
                    throw new InvalidOperationException("Only pending return requests can be rejected.");

                var now = DateTime.UtcNow;
                request.Status = SaleReturnStatus.Rejected;
                request.ProcessedBy = managerId;
                request.ProcessedAt = now;
                request.ReturnDate = now;
                request.RejectionReason = reason;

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
            throw new InvalidOperationException("Sales return requests and posted return transactions are immutable.");

        public Task DeleteAsync(int id) =>
            throw new InvalidOperationException("Sales return requests and posted return transactions are immutable.");
    }
}
