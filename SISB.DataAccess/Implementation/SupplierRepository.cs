using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class SupplierRepository : ISupplierRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public SupplierRepository(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<List<Supplier>> GetAllAsync()
        {
            return await _dbContext.Suppliers
                .AsNoTracking()
                .OrderByDescending(s => s.SupplierId)
                .ToListAsync();
        }

        public async Task<Supplier?> GetByIdAsync(int id)
        {
            return await _dbContext.Suppliers
                .FirstOrDefaultAsync(s => s.SupplierId == id);
        }

        public async Task AddAsync(Supplier supplier)
        {
            await _dbContext.Suppliers.AddAsync(supplier);

            await _dbContext.SaveChangesAsync();
        }

        public async Task UpdateAsync(Supplier supplier)
        {
            // The entity returned by GetByIdAsync is already tracked.
            await _dbContext.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var supplier = await _dbContext.Suppliers
                .FindAsync(id);

            if (supplier == null)
                return;

            // Physical deletion is not recommended for suppliers
            // because purchasing history and balances must be retained.
            supplier.IsActive = false;

            await _dbContext.SaveChangesAsync();
        }
    }
}