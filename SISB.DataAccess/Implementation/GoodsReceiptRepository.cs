using Microsoft.EntityFrameworkCore;
using System.Data;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class GoodsReceiptRepository : IGoodsReceiptRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public GoodsReceiptRepository(ApplicationDbContext dbContext) => _dbContext = dbContext;

        public async Task<List<GoodsReceipt>> GetAllAsync() =>
            await _dbContext.GoodsReceipts
                .Include(x => x.PurchaseOrder).ThenInclude(x => x.Supplier)
                .Include(x => x.ReceivedByUser)
                .Include(x => x.Items).ThenInclude(x => x.Product)
                .OrderByDescending(x => x.GoodsReceiptId).ToListAsync();

        public async Task<GoodsReceipt?> GetByIdAsync(int id) =>
            await _dbContext.GoodsReceipts
                .Include(x => x.PurchaseOrder).ThenInclude(x => x.Supplier)
                .Include(x => x.ReceivedByUser)
                .Include(x => x.Items).ThenInclude(x => x.Product)
                .FirstOrDefaultAsync(x => x.GoodsReceiptId == id);

        public async Task AddAsync(GoodsReceipt goodsReceipt)
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var purchaseOrder = await _dbContext.PurchaseOrders
                    .Include(po => po.Items).ThenInclude(i => i.Product)
                    .FirstOrDefaultAsync(po => po.PurchaseOrderId == goodsReceipt.PurchaseOrderId);

                if (purchaseOrder == null)
                    throw new InvalidOperationException("Purchase order not found.");

                if (purchaseOrder.Status != PurchaseOrderStatus.Approved &&
                    purchaseOrder.Status != PurchaseOrderStatus.PartiallyReceived)
                    throw new InvalidOperationException("Only approved or partially received orders can be received.");

                if (goodsReceipt.Items == null || !goodsReceipt.Items.Any(i => i.QuantityReceived > 0))
                    throw new InvalidOperationException("Enter at least one received quantity.");

                var receivedValue = 0m;
                foreach (var receivedItem in goodsReceipt.Items)
                {
                    var orderItem = purchaseOrder.Items
                        .FirstOrDefault(i => i.PurchaseOrderItemId == receivedItem.PurchaseOrderItemId);

                    if (orderItem == null || receivedItem.ProductId != orderItem.ProductId)
                        throw new InvalidOperationException("A received line does not match the approved purchase order.");

                    if (receivedItem.QuantityReceived <= 0 ||
                        receivedItem.QuantityReceived != decimal.Truncate(receivedItem.QuantityReceived))
                        throw new InvalidOperationException("Received quantity must be a positive whole number.");

                    var remaining = orderItem.QtyOrdered - orderItem.QtyReceived;
                    if (receivedItem.QuantityReceived > remaining)
                        throw new InvalidOperationException(
                            $"Received quantity exceeds the remaining quantity for {orderItem.Product.Name}.");

                    var product = orderItem.Product;
                    var oldQuantity = product.StockCount;
                    var receiveQuantity = receivedItem.QuantityReceived;
                    var newQuantity = oldQuantity + receiveQuantity;

                    // Weighted Average Cost is recalculated at receipt time (BR-03).
                    product.WAC = newQuantity <= 0
                        ? orderItem.UnitCost
                        : ((oldQuantity * product.WAC) + (receiveQuantity * orderItem.UnitCost)) / newQuantity;

                    // Current stock is changed together with its append-only ledger movement.
                    product.StockCount = checked((int)newQuantity);
                    orderItem.QtyReceived += receiveQuantity;

                    receivedValue += receiveQuantity * orderItem.UnitCost;

                    _dbContext.StockMovements.Add(new StockMovement
                    {
                        ProductId = orderItem.ProductId,
                        Type = StockMovementType.Purchase,
                        Quantity = receiveQuantity,
                        ReferenceType = "GoodsReceipt",
                        Reason = $"Goods received against PO {purchaseOrder.PoNumber}",
                        CreatedBy = goodsReceipt.ReceivedBy,
                        CreatedAt = DateTime.UtcNow
                    });

                    receivedItem.ProductId = orderItem.ProductId;
                    receivedItem.PurchaseOrderItemId = orderItem.PurchaseOrderItemId;
                    receivedItem.UnitCost = orderItem.UnitCost;
                }

                var allReceived = purchaseOrder.Items.All(i => i.QtyReceived >= i.QtyOrdered);
                purchaseOrder.Status = allReceived
                    ? PurchaseOrderStatus.Received
                    : PurchaseOrderStatus.PartiallyReceived;

                var receivedAt = DateTime.UtcNow;
                if (allReceived)
                    purchaseOrder.ReceivedDate = receivedAt;

                // Supplier payable increases only for goods actually received.
                var supplier = await _dbContext.Suppliers
                    .FirstOrDefaultAsync(s => s.SupplierId == purchaseOrder.SupplierId);
                if (supplier == null)
                    throw new InvalidOperationException("The supplier for this order no longer exists.");

                supplier.Balance += receivedValue;

                goodsReceipt.GrnNumber = $"GRN-{receivedAt:yyyyMMddHHmmssfff}";
                goodsReceipt.ReceivedAt = receivedAt;

                await _dbContext.GoodsReceipts.AddAsync(goodsReceipt);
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
            var existing = await _dbContext.GoodsReceipts
                .FirstOrDefaultAsync(g => g.GoodsReceiptId == goodsReceipt.GoodsReceiptId);
            if (existing == null)
                throw new KeyNotFoundException("Goods receipt not found.");

            // Posted GRNs are immutable; corrections must be posted as reversing movements.
            throw new InvalidOperationException("Posted goods receipts are immutable.");
        }

        public async Task DeleteAsync(int id)
        {
            // Posted GRNs are immutable; do not delete the source of inventory movements.
            throw new InvalidOperationException("Posted goods receipts are immutable.");
        }
    }
}
