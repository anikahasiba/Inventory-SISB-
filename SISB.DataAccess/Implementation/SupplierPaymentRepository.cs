using Microsoft.EntityFrameworkCore;
using System.Data;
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
                .Include(p => p.Supplier).Include(p => p.PurchaseOrder)
                .OrderByDescending(p => p.PaymentDate).ToListAsync();

        public Task<SupplierPayment?> GetByIdAsync(int id) =>
            _dbContext.SupplierPayments.FirstOrDefaultAsync(p => p.SupplierPaymentId == id);

        public async Task AddAsync(SupplierPayment supplierPayment)
        {
            if (supplierPayment.Amount <= 0)
                throw new InvalidOperationException("Payment amount must be greater than zero.");

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var supplier = await _dbContext.Suppliers
                    .FirstOrDefaultAsync(s => s.SupplierId == supplierPayment.SupplierId);
                if (supplier == null)
                    throw new InvalidOperationException("Supplier not found.");

                if (supplierPayment.Amount > supplier.Balance)
                    throw new InvalidOperationException("Payment cannot exceed the outstanding supplier balance.");

                if (supplierPayment.PurchaseOrderId.HasValue)
                {
                    var po = await _dbContext.PurchaseOrders
                        .FirstOrDefaultAsync(p => p.PurchaseOrderId == supplierPayment.PurchaseOrderId.Value);
                    if (po == null || po.SupplierId != supplier.SupplierId)
                        throw new InvalidOperationException("The selected purchase order does not belong to this supplier.");
                }

                supplier.Balance -= supplierPayment.Amount;
                supplierPayment.PaymentDate = DateTime.UtcNow;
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

        public async Task UpdateAsync(SupplierPayment supplierPayment) =>
            throw new InvalidOperationException("Posted supplier payments are immutable.");

        public async Task DeleteAsync(int id) =>
            throw new InvalidOperationException("Posted supplier payments are immutable.");
    }
}
