using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class GoodsReceiptRepository : IGoodsReceiptRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public GoodsReceiptRepository(ApplicationDbContext dbContext) => _dbContext = dbContext;

        public async Task<List<GoodsReceipt>> GetAllAsync() =>
            await _dbContext.GoodsReceipts.AsNoTracking()
                .Include(x => x.PurchaseOrder).ThenInclude(x => x.Supplier)
                .Include(x => x.ReceivedByUser)
                .Include(x => x.Items).ThenInclude(x => x.Product)
                .OrderByDescending(x => x.ReceivedAt).ToListAsync();

        public async Task<GoodsReceipt?> GetByIdAsync(int id) =>
            await _dbContext.GoodsReceipts
                .Include(x => x.PurchaseOrder).ThenInclude(x => x.Supplier)
                .Include(x => x.ReceivedByUser)
                .Include(x => x.Items).ThenInclude(x => x.Product)
                .FirstOrDefaultAsync(x => x.GoodsReceiptId == id);

        public async Task AddAsync(GoodsReceipt goodsReceipt)
        {
            ArgumentNullException.ThrowIfNull(goodsReceipt);
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                var purchaseOrder = await _dbContext.PurchaseOrders
                    .Include(po => po.Supplier)
                    .Include(po => po.Items).ThenInclude(i => i.Product)
                    .FirstOrDefaultAsync(po => po.PurchaseOrderId == goodsReceipt.PurchaseOrderId);

                if (purchaseOrder == null) throw new InvalidOperationException("Purchase order not found.");
                if (purchaseOrder.Status != PurchaseOrderStatus.Approved &&
                    purchaseOrder.Status != PurchaseOrderStatus.PartiallyReceived)
                    throw new InvalidOperationException("Only approved or partially received orders can be received.");
                if (goodsReceipt.Items == null || !goodsReceipt.Items.Any(i => i.QuantityReceived > 0))
                    throw new InvalidOperationException("Enter at least one received quantity.");

                decimal receiptValue = 0;
                var receiptMovements = new List<StockMovement>();

                foreach (var receivedItem in goodsReceipt.Items)
                {
                    var orderItem = purchaseOrder.Items.FirstOrDefault(i =>
                        i.PurchaseOrderItemId == receivedItem.PurchaseOrderItemId);
                    if (orderItem == null) throw new InvalidOperationException("Invalid purchase order item.");
                    if (receivedItem.ProductId != orderItem.ProductId)
                        throw new InvalidOperationException("Product does not match the purchase order.");
                    if (receivedItem.QuantityReceived <= 0 ||
                        receivedItem.QuantityReceived != decimal.Truncate(receivedItem.QuantityReceived))
                        throw new InvalidOperationException("Received quantity must be a positive whole number because Product.StockCount is an integer.");

                    var remaining = orderItem.QtyOrdered - orderItem.QtyReceived;
                    if (receivedItem.QuantityReceived > remaining)
                        throw new InvalidOperationException($"Received quantity exceeds the remaining quantity for {orderItem.Product.Name}.");

                    var product = orderItem.Product;
                    var oldStock = product.StockCount;
                    var receivedQuantity = checked(decimal.ToInt32(receivedItem.QuantityReceived));
                    var newStock = checked(oldStock + receivedQuantity);
                    var oldInventoryValue = oldStock * product.WAC;
                    var receivedInventoryValue = receivedItem.QuantityReceived * orderItem.UnitCost;

                    product.WAC = newStock > 0
                        ? (oldInventoryValue + receivedInventoryValue) / newStock
                        : orderItem.UnitCost;
                    product.StockCount = newStock;
                    orderItem.QtyReceived += receivedItem.QuantityReceived;
                    receiptValue += receivedInventoryValue;

                    var movement = new StockMovement
                    {
                        ProductId = product.ProductId,
                        Type = StockMovementType.Purchase,
                        Quantity = receivedItem.QuantityReceived,
                        ReferenceType = "GoodsReceipt",
                        Reason = $"Goods received against PO {purchaseOrder.PoNumber}",
                        CreatedBy = goodsReceipt.ReceivedBy,
                        CreatedAt = DateTime.UtcNow
                    };
                    _dbContext.StockMovements.Add(movement);
                    receiptMovements.Add(movement);

                    receivedItem.ProductId = orderItem.ProductId;
                    receivedItem.PurchaseOrderItemId = orderItem.PurchaseOrderItemId;
                    receivedItem.UnitCost = orderItem.UnitCost;
                }

                var allReceived = purchaseOrder.Items.All(i => i.QtyReceived >= i.QtyOrdered);
                purchaseOrder.Status = allReceived
                    ? PurchaseOrderStatus.Received
                    : PurchaseOrderStatus.PartiallyReceived;
                if (allReceived) purchaseOrder.ReceivedDate = DateTime.UtcNow;

                // Supplier.Balance is the payable amount created by received goods.
                purchaseOrder.Supplier.Balance += receiptValue;
                goodsReceipt.GrnNumber = $"GRN-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
                goodsReceipt.ReceivedAt = DateTime.UtcNow;

                await _dbContext.GoodsReceipts.AddAsync(goodsReceipt);
                await _dbContext.SaveChangesAsync();
                foreach (var movement in receiptMovements)
                    movement.ReferenceId = goodsReceipt.GoodsReceiptId;

                _dbContext.AuditLogs.Add(new AuditLog
                {
                    UserId = goodsReceipt.ReceivedBy,
                    Entity = "GoodsReceipt",
                    Action = "Create",
                    NewValue = $"GRN {goodsReceipt.GrnNumber}; GoodsReceiptId={goodsReceipt.GoodsReceiptId}; PO={purchaseOrder.PoNumber}; ReceivedValue={receiptValue:N2}",
                    CreatedAt = DateTime.UtcNow
                });

                await _dbContext.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // Posted receipts affect stock and supplier balances; correcting entries must be made through a reversal workflow.
        public Task UpdateAsync(GoodsReceipt goodsReceipt) =>
            throw new InvalidOperationException("Posted goods receipts are immutable. Create a correcting transaction instead.");

        public Task DeleteAsync(int id) =>
            throw new InvalidOperationException("Posted goods receipts cannot be deleted because stock and supplier balances have already been updated.");
    }
}