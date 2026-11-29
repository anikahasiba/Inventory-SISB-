using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class CustomerPaymentRepository : ICustomerPaymentRepository
    {
        private readonly ApplicationDbContext _dbContext;
        public CustomerPaymentRepository(ApplicationDbContext dbContext) => _dbContext = dbContext;

        public async Task<List<CustomerPayment>> GetAllAsync() =>
            await _dbContext.CustomerPayments.AsNoTracking()
                .Include(p => p.Customer).Include(p => p.Sale).Include(p => p.ReceivedByUser)
                .OrderByDescending(p => p.PaymentDate).ToListAsync();

        public async Task<CustomerPayment?> GetByIdAsync(int id) =>
            await _dbContext.CustomerPayments.Include(p => p.Customer).Include(p => p.Sale)
                .Include(p => p.ReceivedByUser)
                .FirstOrDefaultAsync(p => p.CustomerPaymentId == id);

        public async Task AddAsync(CustomerPayment customerPayment)
        {
            ArgumentNullException.ThrowIfNull(customerPayment);
            if (customerPayment.Amount <= 0)
                throw new InvalidOperationException("Payment amount must be greater than zero.");

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                var customer = await _dbContext.Customers.FirstOrDefaultAsync(c =>
                    c.CustomerId == customerPayment.CustomerId);
                if (customer == null) throw new InvalidOperationException("Customer not found.");
                if (!customerPayment.SaleId.HasValue)
                    throw new InvalidOperationException("A customer receipt must be allocated to an invoice.");

                var sale = await _dbContext.Sales.FirstOrDefaultAsync(s =>
                    s.SaleId == customerPayment.SaleId.Value);
                if (sale == null || sale.CustomerId != customer.CustomerId || sale.Status != SaleStatus.Confirmed)
                    throw new InvalidOperationException("Select a confirmed invoice belonging to this customer.");

                var invoiceDue = sale.Total - sale.PaidAmount;
                if (customerPayment.Amount > invoiceDue || customerPayment.Amount > customer.DueBalance)
                    throw new InvalidOperationException("Payment cannot exceed the outstanding invoice/customer balance.");

                sale.PaidAmount += customerPayment.Amount;
                customer.DueBalance -= customerPayment.Amount;
                customerPayment.Customer = customer;
                customerPayment.PaymentDate = customerPayment.PaymentDate == default
                    ? DateTime.UtcNow : customerPayment.PaymentDate;

                await _dbContext.CustomerPayments.AddAsync(customerPayment);
                await _dbContext.SaveChangesAsync();

                _dbContext.AuditLogs.Add(new AuditLog
                {
                    UserId = customerPayment.ReceivedBy,
                    Entity = "CustomerPayment",
                    Action = "Create",
                    NewValue = $"CustomerPaymentId={customerPayment.CustomerPaymentId}; CustomerId={customer.CustomerId}; Invoice={sale.InvoiceNo}; Amount={customerPayment.Amount:N2}; Method={customerPayment.PaymentMethod}",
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

        public Task UpdateAsync(CustomerPayment customerPayment) =>
            throw new InvalidOperationException("Posted customer payments are immutable. Record a correcting transaction instead.");

        public Task DeleteAsync(int id) =>
            throw new InvalidOperationException("Posted customer payments cannot be deleted because the customer balance and invoice collection have already been updated.");
    }
}