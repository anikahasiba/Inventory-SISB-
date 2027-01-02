using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;
using System.Data;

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
                .ThenByDescending(p => p.CustomerPaymentId)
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

            if (customerPayment.Amount <= 0m ||
                customerPayment.Amount != decimal.Round(customerPayment.Amount, 2))
                throw new InvalidOperationException("Payment amount must be greater than zero and limited to two decimal places.");

            if (customerPayment.PaymentMethod is not (PaymentMethod.Cash or PaymentMethod.Card or PaymentMethod.MobileBanking))
                throw new InvalidOperationException("Customer collections must use Cash, Card or Mobile Banking.");

            if ((customerPayment.PaymentMethod == PaymentMethod.Card ||
                 customerPayment.PaymentMethod == PaymentMethod.MobileBanking) &&
                string.IsNullOrWhiteSpace(customerPayment.ReferenceNumber))
                throw new InvalidOperationException("A transaction/reference number is required for Card or Mobile Banking.");

            if (!customerPayment.SaleId.HasValue)
                throw new InvalidOperationException("Select the outstanding invoice this payment belongs to.");

            if (string.IsNullOrWhiteSpace(customerPayment.ReceivedBy))
                throw new InvalidOperationException("The receiving user could not be identified.");

            if (customerPayment.PaymentDate > DateTime.UtcNow.AddMinutes(1))
                throw new InvalidOperationException("Payment date cannot be in the future.");

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                var customer = await _dbContext.Customers
                    .FirstOrDefaultAsync(c =>
                        c.CustomerId == customerPayment.CustomerId && c.IsActive);

                if (customer == null)
                    throw new InvalidOperationException("The selected customer is inactive or missing.");

                var sale = await _dbContext.Sales
                    .FirstOrDefaultAsync(s =>
                        s.SaleId == customerPayment.SaleId.Value &&
                        s.CustomerId == customerPayment.CustomerId);

                if (sale == null)
                    throw new InvalidOperationException("The selected invoice does not belong to this customer.");

                if (sale.Status is SaleStatus.Voided or SaleStatus.Returned)
                    throw new InvalidOperationException("Payments cannot be collected for a voided or fully returned invoice.");

                var invoiceDue = Math.Max(0m, sale.Total - sale.PaidAmount);
                if (invoiceDue <= 0m)
                    throw new InvalidOperationException("This invoice is already fully paid.");

                if (customer.DueBalance <= 0m)
                    throw new InvalidOperationException("This customer has no outstanding balance.");

                if (customerPayment.Amount > invoiceDue)
                    throw new InvalidOperationException($"Payment exceeds this invoice's outstanding amount of ৳{invoiceDue:N2}.");

                if (customerPayment.Amount > customer.DueBalance)
                    throw new InvalidOperationException($"Payment exceeds the customer's total outstanding balance of ৳{customer.DueBalance:N2}.");

                sale.PaidAmount = decimal.Round(
                    sale.PaidAmount + customerPayment.Amount,
                    2,
                    MidpointRounding.AwayFromZero);

                customer.DueBalance = decimal.Round(
                    Math.Max(0m, customer.DueBalance - customerPayment.Amount),
                    2,
                    MidpointRounding.AwayFromZero);

                customerPayment.Customer = customer;
                customerPayment.Sale = sale;
                customerPayment.PaymentDate = DateTime.SpecifyKind(customerPayment.PaymentDate, DateTimeKind.Utc);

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

        public Task UpdateAsync(CustomerPayment customerPayment) =>
            throw new InvalidOperationException("Posted customer payments are immutable. Record a correcting transaction instead of editing a payment.");

        public Task DeleteAsync(int id) =>
            throw new InvalidOperationException("Posted customer payments are immutable. Record a correcting transaction instead of deleting a payment.");
    }
}