using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class CustomerRepository : ICustomerRepository
    {
        private readonly ApplicationDbContext _context;

        public CustomerRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET ALL CUSTOMERS
        public async Task<List<Customer>> GetAllAsync()
        {
            return await _context.Customers
                .AsNoTracking()
                .OrderBy(c => c.Name)
                .ToListAsync();
        }

        // GET CUSTOMER BY ID
        public async Task<Customer?> GetByIdAsync(int id)
        {
            return await _context.Customers
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.CustomerId == id);
        }

        // ADD CUSTOMER
        public async Task AddAsync(Customer customer)
        {
            await _context.Customers.AddAsync(customer);
            await _context.SaveChangesAsync();
        }

        // UPDATE CUSTOMER INFORMATION
        public async Task UpdateAsync(Customer customer)
        {
            var existingCustomer = await _context.Customers
                .FirstOrDefaultAsync(c => c.CustomerId == customer.CustomerId);

            if (existingCustomer == null)
            {
                throw new KeyNotFoundException("Customer not found.");
            }

            existingCustomer.Name = customer.Name.Trim();
            existingCustomer.Phone = customer.Phone?.Trim();
            existingCustomer.Email = customer.Email?.Trim();
            existingCustomer.Address = customer.Address?.Trim();
            existingCustomer.CreditLimit = customer.CreditLimit;

            // Do not update IsActive here.
            // Activation/deactivation has a separate method.

            // DueBalance is maintained by sales and payment operations.

            await _context.SaveChangesAsync();
        }

        // ACTIVATE / DEACTIVATE CUSTOMER
        public async Task<bool> SetActiveAsync(int id, bool isActive)
        {
            var customer = await _context.Customers
                .FirstOrDefaultAsync(c => c.CustomerId == id);

            if (customer == null)
            {
                return false;
            }

            customer.IsActive = isActive;

            await _context.SaveChangesAsync();

            return true;
        }

        // DELETE CUSTOMER
        // Soft deactivation is safer for customers with transaction history.
        public async Task DeleteAsync(int id)
        {
            await SetActiveAsync(id, false);
        }
    }
}