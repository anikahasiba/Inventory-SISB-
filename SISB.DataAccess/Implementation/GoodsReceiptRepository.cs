using System.Data;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class GoodsReceiptRepository : IGoodsReceiptRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public GoodsReceiptRepository(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<List<GoodsReceipt>> GetAllAsync()
        {
            return await _dbContext.GoodsReceipts
                .AsNoTracking()
                .Include(x => x.PurchaseOrder)
                    .ThenInclude(x => x.Supplier)
                .Include(x => x.ReceivedByUser)
                .Include(x => x.Items)
                    .ThenInclude(x => x.Product)
                .OrderByDescending(x => x.GoodsReceiptId)
                .ToListAsync();
        }

        public async Task<GoodsReceipt?> GetByIdAsync(int id)
        {
            return await _dbContext.GoodsReceipts
                .Include(x => x.PurchaseOrder)
                    .ThenInclude(x => x.Supplier)
                .Include(x => x.ReceivedByUser)
                .Include(x => x.Items)
                    .ThenInclude(x => x.Product)
                .FirstOrDefaultAsync(x => x.GoodsReceiptId == id);
        }

        public async Task AddAsync(GoodsReceipt goodsReceipt)
        {
            ArgumentNullException.ThrowIfNull(goodsReceipt);

            await using var transaction = await _dbContext.Database
                .BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                if (string.IsNullOrWhiteSpace(goodsReceipt.ReceivedBy))
                    throw new InvalidOperationException("A signed-in user is required to receive goods.");

                var purchaseOrder = await _dbContext.PurchaseOrders
                    .Include(po => po.Supplier)
                    .Include(po => po.Items)
                        .ThenInclude(i => i.Product)
                    .FirstOrDefaultAsync(po => po.PurchaseOrderId == goodsReceipt.PurchaseOrderId);

                if (purchaseOrder == null)
                    throw new InvalidOperationException("Purchase order not found.");

                if (purchaseOrder.Status != PurchaseOrderStatus.Approved &&
                    purchaseOrder.Status != PurchaseOrderStatus.PartiallyReceived)
                    throw new InvalidOperationException(
                        "Only approved or partially received orders can be received.");

                if (goodsReceipt.Items == null || goodsReceipt.Items.Count == 0)
                    throw new InvalidOperationException("Enter at least one received quantity.");

                if (goodsReceipt.Items.GroupBy(i => i.PurchaseOrderItemId).Any(g => g.Count() > 1))
                    throw new InvalidOperationException(
                        "A purchase-order line can appear only once on a goods receipt.");

                decimal receivedPayable = 0m;
                foreach (var receivedItem in goodsReceipt.Items)
                {
                    var orderItem = purchaseOrder.Items
                        .FirstOrDefault(i => i.PurchaseOrderItemId == receivedItem.PurchaseOrderItemId);

                    if (orderItem == null)
                        throw new InvalidOperationException("Invalid purchase order item.");

                    if (receivedItem.ProductId != orderItem.ProductId)
                        throw new InvalidOperationException("Product does not match the purchase order.");

                    if (!orderItem.Product.IsActive)
                        throw new InvalidOperationException(
                            $"Product {orderItem.Product.Name} is inactive and cannot be received.");

                    if (receivedItem.QuantityReceived <= 0 ||
                        receivedItem.QuantityReceived != Math.Truncate(receivedItem.QuantityReceived) ||
                        receivedItem.QuantityReceived > int.MaxValue)
                    {
                        throw new InvalidOperationException(
                            "Received quantity must be a positive whole number.");
                    }

                    var remaining = orderItem.QtyOrdered - orderItem.QtyReceived;
                    if (receivedItem.QuantityReceived > remaining)
                        throw new InvalidOperationException(
                            $"Received quantity exceeds the remaining quantity for {orderItem.Product.Name}.");

                    var product = orderItem.Product;
                    var previousQuantity = product.StockCount;
                    var incomingQuantity = checked((int)receivedItem.QuantityReceived);
                    var newQuantity = checked(previousQuantity + incomingQuantity);

                    // Update weighted-average cost from the actual PO line cost,
                    // not the editable cost sent by the browser.
                    if (newQuantity > 0)
                    {
                        var previousValue = previousQuantity * product.WAC;
                        var incomingValue = receivedItem.QuantityReceived * orderItem.UnitCost;
                        product.WAC = Math.Round(
                            (previousValue + incomingValue) / newQuantity,
                            2,
                            MidpointRounding.AwayFromZero);
                    }

                    product.StockCount = newQuantity;
                    orderItem.QtyReceived += receivedItem.QuantityReceived;
                    receivedPayable += receivedItem.QuantityReceived * orderItem.UnitCost;

                    receivedItem.ProductId = orderItem.ProductId;
                    receivedItem.PurchaseOrderItemId = orderItem.PurchaseOrderItemId;
                    receivedItem.UnitCost = orderItem.UnitCost;
                }

                purchaseOrder.Supplier.Balance += receivedPayable;

                var allReceived = purchaseOrder.Items.All(i => i.QtyReceived >= i.QtyOrdered);
                purchaseOrder.Status = allReceived
                    ? PurchaseOrderStatus.Received
                    : PurchaseOrderStatus.PartiallyReceived;

                if (allReceived)
                    purchaseOrder.ReceivedDate = DateTime.UtcNow;

                goodsReceipt.GrnNumber =
                    $"GRN-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}"[..30];
                goodsReceipt.ReceivedAt = DateTime.UtcNow;

                await _dbContext.GoodsReceipts.AddAsync(goodsReceipt);
                await _dbContext.SaveChangesAsync(); // Persist receipt and stock/order totals first.

                foreach (var item in goodsReceipt.Items)
                {
                    _dbContext.StockMovements.Add(new StockMovement
                    {
                        ProductId = item.ProductId,
                        ProductBatchId = item.ProductBatchId,
                        Type = StockMovementType.Purchase,
                        Quantity = item.QuantityReceived,
                        ReferenceType = "GoodsReceipt",
                        ReferenceId = goodsReceipt.GoodsReceiptId,
                        Reason = $"Goods received against PO {purchaseOrder.PoNumber}",
                        CreatedBy = goodsReceipt.ReceivedBy,
                        CreatedAt = goodsReceipt.ReceivedAt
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

        public async Task UpdateAsync(GoodsReceipt goodsReceipt)
        {
            throw new InvalidOperationException(
                "Posted goods receipts are immutable. Use a stock adjustment or return workflow.");
        }

        public async Task DeleteAsync(int id)
        {
            throw new InvalidOperationException(
                "Posted goods receipts cannot be deleted because they affect inventory and the stock ledger.");
        }
    }
}