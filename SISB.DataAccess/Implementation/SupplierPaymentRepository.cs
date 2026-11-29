using System.Data;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class SupplierPaymentRepository : ISupplierPaymentRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public SupplierPaymentRepository(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<List<SupplierPayment>> GetAllAsync()
        {
            return await _dbContext.SupplierPayments
                .AsNoTracking()
                .Include(p => p.Supplier)
                .Include(p => p.PurchaseOrder)
                .Include(p => p.CreatedByUser)
                .OrderByDescending(p => p.PaymentDate)
                .ToListAsync();
        }

        public async Task<SupplierPayment?> GetByIdAsync(int id)
        {
            return await _dbContext.SupplierPayments
                .Include(p => p.Supplier)
                .Include(p => p.PurchaseOrder)
                .Include(p => p.CreatedByUser)
                .FirstOrDefaultAsync(p => p.SupplierPaymentId == id);
        }

        public async Task AddAsync(SupplierPayment supplierPayment)
        {
            ArgumentNullException.ThrowIfNull(supplierPayment);
            await using var transaction = await _dbContext.Database
                .BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                if (supplierPayment.Amount <= 0)
                    throw new InvalidOperationException("Payment amount must be greater than zero.");
                if (string.IsNullOrWhiteSpace(supplierPayment.CreatedBy))
                    throw new InvalidOperationException("A signed-in user is required to record a payment.");

                var supplier = await _dbContext.Suppliers
                    .FirstOrDefaultAsync(s => s.SupplierId == supplierPayment.SupplierId);
                if (supplier == null)
                    throw new InvalidOperationException("Supplier not found.");

                if (supplierPayment.Amount > supplier.Balance)
                    throw new InvalidOperationException("Payment cannot exceed the supplier's outstanding payable balance.");

                if (supplierPayment.PurchaseOrderId.HasValue)
                {
                    var purchaseOrder = await _dbContext.PurchaseOrders
                        .Include(po => po.Supplier)
                        .FirstOrDefaultAsync(po =>
                            po.PurchaseOrderId == supplierPayment.PurchaseOrderId.Value);
                    if (purchaseOrder == null || purchaseOrder.SupplierId != supplier.SupplierId)
                        throw new InvalidOperationException("The selected purchase order does not belong to this supplier.");
                }

                supplier.Balance -= supplierPayment.Amount;
                supplierPayment.PaymentDate = DateTime.UtcNow;
                supplierPayment.PaymentStatus = "Completed";

                await _dbContext.SupplierPayments.AddAsync(supplierPayment);
                await _dbContext.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // Payment records are immutable accounting entries. Correct mistakes with
        // a reversing payment rather than modifying the original transaction.
        public Task UpdateAsync(SupplierPayment supplierPayment)
            => throw new InvalidOperationException("Supplier payments are immutable. Record a reversing payment to correct an entry.");

        public Task DeleteAsync(int id)
            => throw new InvalidOperationException("Supplier payments cannot be deleted because they affect supplier balances.");
    }
}