using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class PurchaseOrderRepository : IPurchaseOrderRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public PurchaseOrderRepository(ApplicationDbContext dbContext) => _dbContext = dbContext;

        public async Task<List<PurchaseOrder>> GetAllAsync() =>
            await _dbContext.PurchaseOrders.AsNoTracking()
                .Include(po => po.Supplier)
                .Include(po => po.CreatedByUser)
                .Include(po => po.Items).ThenInclude(i => i.Product)
                .Include(po => po.GoodsReceipts)
                .Include(po => po.Payments)
                .OrderByDescending(po => po.PurchaseOrderId)
                .ToListAsync();

        public async Task<PurchaseOrder?> GetByIdAsync(int id) =>
            await _dbContext.PurchaseOrders
                .Include(po => po.Supplier)
                .Include(po => po.CreatedByUser)
                .Include(po => po.Items).ThenInclude(i => i.Product)
                .Include(po => po.GoodsReceipts)
                .Include(po => po.Payments)
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == id);

        public async Task AddAsync(PurchaseOrder purchaseOrder)
        {
            ArgumentNullException.ThrowIfNull(purchaseOrder);
            ValidateItems(purchaseOrder.Items);
            purchaseOrder.TotalAmount = purchaseOrder.Items.Sum(i => i.QtyOrdered * i.UnitCost);
            await _dbContext.PurchaseOrders.AddAsync(purchaseOrder);
            await _dbContext.SaveChangesAsync();
        }

        // Reconcile a detached edit form against the tracked draft aggregate.
        public async Task UpdateAsync(PurchaseOrder purchaseOrder)
        {
            ArgumentNullException.ThrowIfNull(purchaseOrder);
            var existing = await _dbContext.PurchaseOrders.Include(po => po.Items)
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == purchaseOrder.PurchaseOrderId);
            if (existing == null) throw new KeyNotFoundException("Purchase order not found.");
            if (existing.Status != PurchaseOrderStatus.Draft)
                throw new InvalidOperationException("Only draft purchase orders can be edited.");

            ValidateItems(purchaseOrder.Items);
            existing.SupplierId = purchaseOrder.SupplierId;
            existing.ExpectedDate = purchaseOrder.ExpectedDate;

            var existingById = existing.Items.ToDictionary(i => i.PurchaseOrderItemId);
            var retainedIds = new HashSet<int>();
            foreach (var submitted in purchaseOrder.Items)
            {
                if (submitted.PurchaseOrderItemId > 0)
                {
                    if (!existingById.TryGetValue(submitted.PurchaseOrderItemId, out var current))
                        throw new InvalidOperationException("A submitted item does not belong to this purchase order.");
                    if (submitted.QtyOrdered < current.QtyReceived)
                        throw new InvalidOperationException("Ordered quantity cannot be less than the quantity already received.");
                    if (current.QtyReceived > 0 && submitted.ProductId != current.ProductId)
                        throw new InvalidOperationException("A product on a partially received purchase line cannot be changed.");

                    current.ProductId = submitted.ProductId;
                    current.QtyOrdered = submitted.QtyOrdered;
                    current.UnitCost = submitted.UnitCost;
                    retainedIds.Add(current.PurchaseOrderItemId);
                }
                else
                {
                    existing.Items.Add(new PurchaseOrderItem
                    {
                        ProductId = submitted.ProductId,
                        QtyOrdered = submitted.QtyOrdered,
                        QtyReceived = 0,
                        UnitCost = submitted.UnitCost
                    });
                }
            }

            foreach (var oldItem in existing.Items.ToList())
            {
                if (oldItem.PurchaseOrderItemId > 0 && !retainedIds.Contains(oldItem.PurchaseOrderItemId))
                {
                    if (oldItem.QtyReceived > 0)
                        throw new InvalidOperationException("A line with received stock cannot be removed.");
                    _dbContext.PurchaseOrderItems.Remove(oldItem);
                }
            }

            existing.TotalAmount = existing.Items.Sum(i => i.QtyOrdered * i.UnitCost);
            await _dbContext.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var purchaseOrder = await _dbContext.PurchaseOrders
                .Include(po => po.GoodsReceipts)
                .Include(po => po.Payments)
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == id);
            if (purchaseOrder == null) return;

            if (purchaseOrder.Status != PurchaseOrderStatus.Draft ||
                purchaseOrder.GoodsReceipts.Any() || purchaseOrder.Payments.Any())
                throw new InvalidOperationException("Only an unreceived, unpaid draft purchase order can be deleted.");

            _dbContext.PurchaseOrders.Remove(purchaseOrder);
            await _dbContext.SaveChangesAsync();
        }

        private static void ValidateItems(ICollection<PurchaseOrderItem>? items)
        {
            if (items == null || items.Count == 0)
                throw new InvalidOperationException("A purchase order must contain at least one item.");

            foreach (var item in items)
            {
                if (item.QtyOrdered <= 0 || item.UnitCost <= 0)
                    throw new InvalidOperationException("Purchase quantity and unit cost must be greater than zero.");
                if (item.QtyOrdered != decimal.Truncate(item.QtyOrdered))
                    throw new InvalidOperationException("Purchase quantity must be a whole number because Product.StockCount is an integer.");
            }
        }
    }
}