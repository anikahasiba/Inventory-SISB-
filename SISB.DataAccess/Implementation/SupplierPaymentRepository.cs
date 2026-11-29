using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class SupplierPaymentRepository : ISupplierPaymentRepository
    {
        private readonly ApplicationDbContext _dbContext;
        public SupplierPaymentRepository(ApplicationDbContext dbContext) => _dbContext = dbContext;

        public async Task<List<SupplierPayment>> GetAllAsync() =>
            await _dbContext.SupplierPayments.AsNoTracking()
                .Include(p => p.Supplier).Include(p => p.PurchaseOrder).Include(p => p.CreatedByUser)
                .OrderByDescending(p => p.PaymentDate).ToListAsync();

        public async Task<SupplierPayment?> GetByIdAsync(int id) =>
            await _dbContext.SupplierPayments.Include(p => p.Supplier).Include(p => p.PurchaseOrder)
                .Include(p => p.CreatedByUser)
                .FirstOrDefaultAsync(p => p.SupplierPaymentId == id);

        public async Task AddAsync(SupplierPayment supplierPayment)
        {
            ArgumentNullException.ThrowIfNull(supplierPayment);
            if (supplierPayment.Amount <= 0)
                throw new InvalidOperationException("Payment amount must be greater than zero.");

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                var supplier = await _dbContext.Suppliers.FirstOrDefaultAsync(s =>
                    s.SupplierId == supplierPayment.SupplierId);
                if (supplier == null) throw new InvalidOperationException("Supplier not found.");

                if (supplierPayment.PurchaseOrderId.HasValue)
                {
                    var purchaseOrder = await _dbContext.PurchaseOrders.FirstOrDefaultAsync(po =>
                        po.PurchaseOrderId == supplierPayment.PurchaseOrderId.Value);
                    if (purchaseOrder == null || purchaseOrder.SupplierId != supplier.SupplierId)
                        throw new InvalidOperationException("The selected purchase order does not belong to this supplier.");
                    if (purchaseOrder.Status != PurchaseOrderStatus.Received &&
                        purchaseOrder.Status != PurchaseOrderStatus.PartiallyReceived)
                        throw new InvalidOperationException("Supplier payments can only reference a received or partially received purchase order.");

                    var receivedValue = await _dbContext.GoodsReceiptItems
                        .Where(i => i.GoodsReceipt.PurchaseOrderId == purchaseOrder.PurchaseOrderId)
                        .SumAsync(i => (decimal?)(i.QuantityReceived * i.UnitCost)) ?? 0m;
                    var previouslyAllocated = await _dbContext.SupplierPayments
                        .Where(p => p.PurchaseOrderId == purchaseOrder.PurchaseOrderId &&
                                    p.PaymentStatus == "Completed")
                        .SumAsync(p => (decimal?)p.Amount) ?? 0m;
                    if (supplierPayment.Amount > receivedValue - previouslyAllocated)
                        throw new InvalidOperationException("Payment exceeds the remaining payable amount for this purchase order.");
                }

                if (supplierPayment.Amount > supplier.Balance)
                    throw new InvalidOperationException("Payment cannot exceed the outstanding supplier balance.");

                supplier.Balance -= supplierPayment.Amount;
                supplierPayment.Supplier = supplier;
                supplierPayment.PaymentDate = supplierPayment.PaymentDate == default
                    ? DateTime.UtcNow : supplierPayment.PaymentDate;
                supplierPayment.PaymentStatus = "Completed";

                await _dbContext.SupplierPayments.AddAsync(supplierPayment);
                await _dbContext.SaveChangesAsync();

                _dbContext.AuditLogs.Add(new AuditLog
                {
                    UserId = supplierPayment.CreatedBy,
                    Entity = "SupplierPayment",
                    Action = "Create",
                    NewValue = $"SupplierPaymentId={supplierPayment.SupplierPaymentId}; SupplierId={supplier.SupplierId}; PurchaseOrderId={supplierPayment.PurchaseOrderId?.ToString() ?? "General"}; Amount={supplierPayment.Amount:N2}; Method={supplierPayment.PaymentMethod}",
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

        public Task UpdateAsync(SupplierPayment supplierPayment) =>
            throw new InvalidOperationException("Posted supplier payments are immutable. Record a correcting transaction instead.");

        public Task DeleteAsync(int id) =>
            throw new InvalidOperationException("Posted supplier payments cannot be deleted because the payable balance has already been updated.");
    }
}