using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Framework.Time;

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
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable);

            var purchaseOrder = await _dbContext.PurchaseOrders
                .Include(po => po.Items)
                    .ThenInclude(i => i.Product)
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == goodsReceipt.PurchaseOrderId);

            if (purchaseOrder == null)
                throw new InvalidOperationException("Purchase order not found.");

            if (purchaseOrder.Status != PurchaseOrderStatus.Approved &&
                purchaseOrder.Status != PurchaseOrderStatus.PartiallyReceived)
                throw new InvalidOperationException("Only approved or partially received orders can be received.");

            if (purchaseOrder.SupplierResponseStatus != "Confirmed")
                throw new InvalidOperationException(
                    "The supplier must confirm this purchase order before goods can be received.");

            if (goodsReceipt.Items == null || !goodsReceipt.Items.Any(i => i.QuantityReceived > 0))
                throw new InvalidOperationException("Enter at least one received quantity.");

            foreach (var receivedItem in goodsReceipt.Items)
            {
                var orderItem = purchaseOrder.Items
                    .FirstOrDefault(i => i.PurchaseOrderItemId == receivedItem.PurchaseOrderItemId);

                if (orderItem == null)
                    throw new InvalidOperationException("Invalid purchase order item.");

                if (receivedItem.ProductId != orderItem.ProductId)
                    throw new InvalidOperationException("Product does not match the purchase order.");

                if (receivedItem.QuantityReceived <= 0)
                    throw new InvalidOperationException("Received quantity must be greater than zero.");

                if (receivedItem.QuantityReceived != Math.Truncate(receivedItem.QuantityReceived))
                    throw new InvalidOperationException(
                        "Fractional quantities are not supported because Product.StockCount is an integer.");

                var remaining = orderItem.QtyOrdered - orderItem.QtyReceived;

                if (receivedItem.QuantityReceived > remaining)
                    throw new InvalidOperationException(
                        $"Received quantity exceeds the remaining quantity for {orderItem.Product.Name}.");

                // Use the trusted PO line cost, not the posted GRN value.
                // WAC is recalculated before increasing the on-hand quantity.
                orderItem.Product.WAC = InventoryCosting.CalculateWeightedAverageCost(
                    orderItem.Product.StockCount,
                    orderItem.Product.WAC,
                    receivedItem.QuantityReceived,
                    orderItem.UnitCost,
                    orderItem.Product.PurchasePrice);

                orderItem.QtyReceived += receivedItem.QuantityReceived;
                orderItem.Product.StockCount += checked((int)receivedItem.QuantityReceived);

                _dbContext.StockMovements.Add(new StockMovement
                {
                    ProductId = orderItem.ProductId,
                    Type = StockMovementType.Purchase,
                    Quantity = receivedItem.QuantityReceived,
                    ReferenceType = "GoodsReceipt",
                    Reason = $"Goods received against PO {purchaseOrder.PoNumber}",
                    CreatedBy = goodsReceipt.ReceivedBy,
                    CreatedAt = goodsReceipt.ReceivedAt
                });

                receivedItem.ProductId = orderItem.ProductId;
                receivedItem.PurchaseOrderItemId = orderItem.PurchaseOrderItemId;
                receivedItem.UnitCost = orderItem.UnitCost;
            }

            var allReceived = purchaseOrder.Items.All(
                i => i.QtyReceived >= i.QtyOrdered);

            purchaseOrder.Status = allReceived
                ? PurchaseOrderStatus.Received
                : PurchaseOrderStatus.PartiallyReceived;

            if (allReceived)
                purchaseOrder.ReceivedDate = DateTime.UtcNow;

            goodsReceipt.GrnNumber = $"GRN-{BangladeshTime.Now:yyyyMMddHHmmssfff}";
            goodsReceipt.ReceivedAt = DateTime.UtcNow;

            await _dbContext.GoodsReceipts.AddAsync(goodsReceipt);
            await _dbContext.SaveChangesAsync();

            await transaction.CommitAsync();
        }

        public async Task UpdateAsync(GoodsReceipt goodsReceipt)
        {
            _dbContext.GoodsReceipts.Update(goodsReceipt);
            await _dbContext.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var receipt = await _dbContext.GoodsReceipts.FindAsync(id);

            if (receipt == null)
                return;

            _dbContext.GoodsReceipts.Remove(receipt);
            await _dbContext.SaveChangesAsync();
        }
    }
}