using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class SupplierRepository : ISupplierRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public SupplierRepository(ApplicationDbContext dbContext) => _dbContext = dbContext;

        public async Task<List<Supplier>> GetAllAsync() =>
            await _dbContext.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToListAsync();

        public async Task<Supplier?> GetByIdAsync(int id) =>
            await _dbContext.Suppliers.FirstOrDefaultAsync(s => s.SupplierId == id);

        public async Task AddAsync(Supplier supplier)
        {
            ArgumentNullException.ThrowIfNull(supplier);
            supplier.Name = supplier.Name.Trim();
            supplier.Phone = supplier.Phone?.Trim();
            supplier.Email = supplier.Email?.Trim();
            supplier.Address = supplier.Address?.Trim();
            supplier.Balance = 0;
            await _dbContext.Suppliers.AddAsync(supplier);
            await _dbContext.SaveChangesAsync();
        }

        // Balance is maintained by goods receipts and supplier payments, not the profile form.
        public async Task UpdateAsync(Supplier supplier)
        {
            ArgumentNullException.ThrowIfNull(supplier);
            var existing = await _dbContext.Suppliers.FirstOrDefaultAsync(s => s.SupplierId == supplier.SupplierId);
            if (existing == null) throw new KeyNotFoundException("Supplier not found.");

            existing.Name = supplier.Name.Trim();
            existing.Phone = supplier.Phone?.Trim();
            existing.Email = supplier.Email?.Trim();
            existing.Address = supplier.Address?.Trim();
            existing.PaymentTerms = supplier.PaymentTerms?.Trim();
            existing.LeadTimeDays = supplier.LeadTimeDays;
            existing.IsActive = supplier.IsActive;
            await _dbContext.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var supplier = await _dbContext.Suppliers.FirstOrDefaultAsync(s => s.SupplierId == id);
            if (supplier == null) return;
            supplier.IsActive = false;
            await _dbContext.SaveChangesAsync();
        }
    }
}