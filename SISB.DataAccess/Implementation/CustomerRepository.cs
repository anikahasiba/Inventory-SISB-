using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class CustomerRepository : ICustomerRepository
    {
        private readonly ApplicationDbContext _context;

        public CustomerRepository(ApplicationDbContext context) => _context = context;

        public async Task<List<Customer>> GetAllAsync() =>
            await _context.Customers.AsNoTracking().OrderBy(c => c.Name).ToListAsync();

        public async Task<Customer?> GetByIdAsync(int id) =>
            await _context.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.CustomerId == id);

        public async Task AddAsync(Customer customer)
        {
            ArgumentNullException.ThrowIfNull(customer);
            customer.Name = customer.Name.Trim();
            customer.Phone = customer.Phone?.Trim();
            customer.Email = customer.Email?.Trim();
            customer.Address = customer.Address?.Trim();
            customer.DueBalance = 0;
            await _context.Customers.AddAsync(customer);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(Customer customer)
        {
            ArgumentNullException.ThrowIfNull(customer);
            var existing = await _context.Customers.FirstOrDefaultAsync(c => c.CustomerId == customer.CustomerId);
            if (existing == null) throw new KeyNotFoundException("Customer not found.");

            existing.Name = customer.Name.Trim();
            existing.Phone = customer.Phone?.Trim();
            existing.Email = customer.Email?.Trim();
            existing.Address = customer.Address?.Trim();
            existing.CreditLimit = customer.CreditLimit;
            existing.IsActive = customer.IsActive;
            // DueBalance is calculated from confirmed sales and collections.
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var customer = await _context.Customers.FirstOrDefaultAsync(c => c.CustomerId == id);
            if (customer == null) return;
            customer.IsActive = false;
            await _context.SaveChangesAsync();
        }
    }
}