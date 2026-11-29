using System.Data;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class CustomerPaymentRepository : ICustomerPaymentRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public CustomerPaymentRepository(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<List<CustomerPayment>> GetAllAsync()
        {
            return await _dbContext.CustomerPayments
                .AsNoTracking()
                .Include(p => p.Customer)
                .Include(p => p.Sale)
                .Include(p => p.ReceivedByUser)
                .OrderByDescending(p => p.PaymentDate)
                .ToListAsync();
        }

        public async Task<CustomerPayment?> GetByIdAsync(int id)
        {
            return await _dbContext.CustomerPayments
                .Include(p => p.Customer)
                .Include(p => p.Sale)
                .Include(p => p.ReceivedByUser)
                .FirstOrDefaultAsync(p => p.CustomerPaymentId == id);
        }

        public async Task AddAsync(CustomerPayment customerPayment)
        {
            ArgumentNullException.ThrowIfNull(customerPayment);
            await using var transaction = await _dbContext.Database
                .BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                if (customerPayment.Amount <= 0)
                    throw new InvalidOperationException("Payment amount must be greater than zero.");
                if (string.IsNullOrWhiteSpace(customerPayment.ReceivedBy))
                    throw new InvalidOperationException("A signed-in user is required to record a payment.");

                var customer = await _dbContext.Customers
                    .FirstOrDefaultAsync(c => c.CustomerId == customerPayment.CustomerId);
                if (customer == null)
                    throw new InvalidOperationException("Customer not found.");

                if (customerPayment.Amount > customer.DueBalance)
                    throw new InvalidOperationException("Payment cannot exceed the customer's outstanding balance.");

                if (!customerPayment.SaleId.HasValue)
                    throw new InvalidOperationException(
                        "Select the customer invoice this payment settles.");

                var sale = await _dbContext.Sales.FirstOrDefaultAsync(s =>
                    s.SaleId == customerPayment.SaleId.Value);

                if (sale == null || sale.CustomerId != customer.CustomerId ||
                    sale.Status != SaleStatus.Confirmed)
                    throw new InvalidOperationException(
                        "The selected invoice does not belong to this customer or is not payable.");

                if (customerPayment.Amount > sale.Total - sale.PaidAmount)
                    throw new InvalidOperationException(
                        "Payment exceeds the invoice's outstanding amount.");

                sale.PaidAmount += customerPayment.Amount;

                customer.DueBalance -= customerPayment.Amount;
                customerPayment.PaymentDate = DateTime.UtcNow;

                await _dbContext.CustomerPayments.AddAsync(customerPayment);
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
        public Task UpdateAsync(CustomerPayment customerPayment)
            => throw new InvalidOperationException("Customer payments are immutable. Record a reversing payment to correct an entry.");

        public Task DeleteAsync(int id)
            => throw new InvalidOperationException("Customer payments cannot be deleted because they affect customer balances.");
    }
}