using Microsoft.EntityFrameworkCore;
using System.Data;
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
                .Include(p => p.Customer).Include(p => p.Sale)
                .OrderByDescending(p => p.PaymentDate).ToListAsync();

        public Task<CustomerPayment?> GetByIdAsync(int id) =>
            _dbContext.CustomerPayments.FirstOrDefaultAsync(p => p.CustomerPaymentId == id);

        public async Task AddAsync(CustomerPayment customerPayment)
        {
            if (customerPayment.Amount <= 0)
                throw new InvalidOperationException("Payment amount must be greater than zero.");

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var customer = await _dbContext.Customers
                    .FirstOrDefaultAsync(c => c.CustomerId == customerPayment.CustomerId && c.IsActive);
                if (customer == null)
                    throw new InvalidOperationException("Active customer not found.");

                if (customerPayment.Amount > customer.DueBalance)
                    throw new InvalidOperationException("Payment cannot exceed the customer's outstanding due.");

                if (customerPayment.SaleId.HasValue)
                {
                    var sale = await _dbContext.Sales
                        .FirstOrDefaultAsync(s => s.SaleId == customerPayment.SaleId.Value);
                    if (sale == null || sale.CustomerId != customer.CustomerId)
                        throw new InvalidOperationException("The selected invoice does not belong to this customer.");

                    if (customerPayment.Amount > sale.Total - sale.PaidAmount)
                        throw new InvalidOperationException("Payment exceeds the invoice balance.");

                    sale.PaidAmount += customerPayment.Amount;
                }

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

        public async Task UpdateAsync(CustomerPayment customerPayment) =>
            throw new InvalidOperationException("Posted customer payments are immutable.");

        public async Task DeleteAsync(int id) =>
            throw new InvalidOperationException("Posted customer payments are immutable.");
    }
}
