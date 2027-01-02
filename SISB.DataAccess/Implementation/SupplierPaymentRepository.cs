using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;
using System.Data;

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
                .ThenByDescending(p => p.SupplierPaymentId)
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

            if (supplierPayment.Amount <= 0m ||
                supplierPayment.Amount != decimal.Round(supplierPayment.Amount, 2))
                throw new InvalidOperationException("Payment amount must be greater than zero and limited to two decimal places.");

            if (supplierPayment.PaymentMethod is not (PaymentMethod.Cash or PaymentMethod.Card or PaymentMethod.MobileBanking))
                throw new InvalidOperationException("Supplier payments must use Cash, Card or Mobile Banking.");

            if ((supplierPayment.PaymentMethod == PaymentMethod.Card ||
                 supplierPayment.PaymentMethod == PaymentMethod.MobileBanking) &&
                string.IsNullOrWhiteSpace(supplierPayment.ReferenceNumber))
                throw new InvalidOperationException("A transaction/reference number is required for Card or Mobile Banking.");

            if (!string.Equals(supplierPayment.PaymentStatus, "Completed", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Only a completed supplier payment can be posted.");

            if (!supplierPayment.PurchaseOrderId.HasValue)
                throw new InvalidOperationException("Select a purchase order with received goods.");

            if (string.IsNullOrWhiteSpace(supplierPayment.CreatedBy))
                throw new InvalidOperationException("The user recording the payment could not be identified.");

            if (supplierPayment.PaymentDate > DateTime.UtcNow.AddMinutes(1))
                throw new InvalidOperationException("Payment date cannot be in the future.");

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                var supplier = await _dbContext.Suppliers
                    .FirstOrDefaultAsync(s => s.SupplierId == supplierPayment.SupplierId);

                if (supplier == null)
                    throw new InvalidOperationException("The selected supplier does not exist.");

                var order = await _dbContext.PurchaseOrders
                    .Include(p => p.Items)
                    .FirstOrDefaultAsync(p =>
                        p.PurchaseOrderId == supplierPayment.PurchaseOrderId.Value &&
                        p.SupplierId == supplierPayment.SupplierId);

                if (order == null)
                    throw new InvalidOperationException("The selected purchase order does not belong to this supplier.");

                var orderReceivedValue = order.Items.Sum(i => i.QtyReceived * i.UnitCost);
                if (orderReceivedValue <= 0m)
                    throw new InvalidOperationException("A supplier payment cannot be recorded before goods have been received.");

                var orderPaidValue = await _dbContext.SupplierPayments
                    .Where(p => p.PurchaseOrderId == order.PurchaseOrderId &&
                                p.PaymentStatus.ToUpper() == "COMPLETED")
                    .SumAsync(p => (decimal?)p.Amount) ?? 0m;

                var orderDue = Math.Max(0m, orderReceivedValue - orderPaidValue);

                var supplierReceivedValue = await _dbContext.PurchaseOrderItems
                    .Where(i => i.PurchaseOrder.SupplierId == supplier.SupplierId)
                    .SumAsync(i => (decimal?)(i.QtyReceived * i.UnitCost)) ?? 0m;

                var supplierPaidValue = await _dbContext.SupplierPayments
                    .Where(p => p.SupplierId == supplier.SupplierId &&
                                p.PaymentStatus.ToUpper() == "COMPLETED")
                    .SumAsync(p => (decimal?)p.Amount) ?? 0m;

                var supplierDue = Math.Max(0m, supplierReceivedValue - supplierPaidValue);
                var payableNow = Math.Min(orderDue, supplierDue);

                if (payableNow <= 0m)
                    throw new InvalidOperationException("There is no outstanding received-goods balance for this supplier and purchase order.");

                if (supplierPayment.Amount > payableNow)
                    throw new InvalidOperationException($"Payment exceeds the outstanding payable amount of ৳{payableNow:N2}.");

                supplierPayment.Supplier = supplier;
                supplierPayment.PurchaseOrder = order;
                supplierPayment.PaymentDate = DateTime.SpecifyKind(supplierPayment.PaymentDate, DateTimeKind.Utc);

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

        public Task UpdateAsync(SupplierPayment supplierPayment) =>
            throw new InvalidOperationException("Posted supplier payments are immutable. Record a correcting transaction instead of editing a payment.");

        public Task DeleteAsync(int id) =>
            throw new InvalidOperationException("Posted supplier payments are immutable. Record a correcting transaction instead of deleting a payment.");
    }
}