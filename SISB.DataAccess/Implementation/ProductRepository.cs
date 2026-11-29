using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class ProductRepository : IProductRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public ProductRepository(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<List<Product>> GetAllAsync()
        {
            return await _dbContext.Products
                .AsNoTracking()
                .Include(p => p.Category)
                .Include(p => p.PreferredSupplier)
                .OrderBy(p => p.Name)
                .ToListAsync();
        }

        public async Task<Product?> GetByIdAsync(int id)
        {
            return await _dbContext.Products
                .Include(p => p.Category)
                .Include(p => p.PreferredSupplier)
                .FirstOrDefaultAsync(p => p.ProductId == id);
        }

        public async Task AddAsync(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);
            product.Name = product.Name.Trim();
            product.SKU = product.SKU.Trim();
            product.Barcode = string.IsNullOrWhiteSpace(product.Barcode) ? null : product.Barcode.Trim();
            product.StockCount = 0;
            product.WAC = 0;
            await _dbContext.Products.AddAsync(product);
            await _dbContext.SaveChangesAsync();
        }

        // StockCount and WAC are ledger-derived; a product profile edit must never overwrite them.
        public async Task UpdateAsync(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);
            var existing = await _dbContext.Products.FirstOrDefaultAsync(p => p.ProductId == product.ProductId);
            if (existing == null) throw new KeyNotFoundException("Product not found.");

            existing.Name = product.Name.Trim();
            existing.SKU = product.SKU.Trim();
            existing.Barcode = string.IsNullOrWhiteSpace(product.Barcode) ? null : product.Barcode.Trim();
            existing.CategoryId = product.CategoryId;
            existing.PreferredSupplierId = product.PreferredSupplierId;
            existing.Unit = product.Unit.Trim();
            existing.PurchasePrice = product.PurchasePrice;
            existing.SellingPrice = product.SellingPrice;
            existing.ReorderLevel = product.ReorderLevel;
            existing.IsExpiryTracked = product.IsExpiryTracked;
            existing.IsActive = product.IsActive;
            existing.ImageUrl = product.ImageUrl?.Trim();
            await _dbContext.SaveChangesAsync();
        }

        // Preserve historical foreign keys by deactivating, not physically deleting.
        public async Task DeleteAsync(int id)
        {
            var product = await _dbContext.Products.FirstOrDefaultAsync(p => p.ProductId == id);
            if (product == null) return;
            product.IsActive = false;
            await _dbContext.SaveChangesAsync();
        }

        public Task<bool> IsSkuExistsAsync(string sku)
        {
            var normalized = sku.Trim();
            return _dbContext.Products.AnyAsync(p => p.SKU == normalized);
        }
    }
}