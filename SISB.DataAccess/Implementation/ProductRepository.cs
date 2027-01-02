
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
                .OrderByDescending(p => p.ProductId)
                .ToListAsync();
        }

        public async Task<Product?> GetByIdAsync(int id)
        {
            if (id <= 0)
                return null;

            return await _dbContext.Products
                .FirstOrDefaultAsync(p => p.ProductId == id);
        }

        public async Task AddAsync(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);

            await _dbContext.Products.AddAsync(product);
            await _dbContext.SaveChangesAsync();
        }

        public async Task UpdateAsync(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);

            var existing = await _dbContext.Products
                .FirstOrDefaultAsync(p =>
                    p.ProductId == product.ProductId);

            if (existing == null)
                throw new KeyNotFoundException(
                    $"Product {product.ProductId} was not found.");

            // Product master data only.
            existing.Name = product.Name;
            existing.SKU = product.SKU;
            existing.Barcode = product.Barcode;
            existing.CategoryId = product.CategoryId;
            existing.PreferredSupplierId = product.PreferredSupplierId;
            existing.Unit = product.Unit;
            existing.PurchasePrice = product.PurchasePrice;
            existing.SellingPrice = product.SellingPrice;
            existing.ReorderLevel = product.ReorderLevel;
            existing.IsExpiryTracked = product.IsExpiryTracked;
            existing.ImageUrl = product.ImageUrl;

            // Preserve IsActive, StockCount and WAC.

            await _dbContext.SaveChangesAsync();
        }

        public async Task<bool> SetActiveAsync(int id, bool isActive)
        {
            if (id <= 0)
                return false;

            var product = await _dbContext.Products
                .FirstOrDefaultAsync(p => p.ProductId == id);

            if (product == null)
                return false;

            product.IsActive = isActive;

            await _dbContext.SaveChangesAsync();

            return true;
        }

        public async Task DeleteAsync(int id)
        {
            // Physical deletion is intentionally disabled.
            // Use SetActiveAsync(id, false) instead.

            throw new InvalidOperationException(
                "Products must be deactivated instead of physically deleted.");
        }

        public async Task<bool> IsNameExistsAsync(string name, int? excludeProductId = null)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;

            // Compare normalized names so "Rice", " rice " and "RICE" are duplicates.
            var normalizedName = name.Trim().ToUpperInvariant();
            var query = _dbContext.Products.AsNoTracking();

            if (excludeProductId.HasValue)
                query = query.Where(p => p.ProductId != excludeProductId.Value);

            return await query.AnyAsync(p => p.Name.Trim().ToUpper() == normalizedName);
        }

        public async Task<bool> IsSkuExistsAsync(string sku)
        {
            if (string.IsNullOrWhiteSpace(sku))
                return false;

            return await _dbContext.Products
                .AnyAsync(p => p.SKU == sku.Trim());
        }

        public async Task<bool> IsBarcodeExistsAsync(string barcode)
        {
            if (string.IsNullOrWhiteSpace(barcode))
                return false;

            return await _dbContext.Products
                .AnyAsync(p => p.Barcode == barcode.Trim());
        }
    }
}
