
using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class ProductFacade : IProductFacade
    {
        private readonly IProductRepository _productRepository;

        public ProductFacade(IProductRepository productRepository)
        {
            _productRepository = productRepository;
        }

        public Task<List<Product>> GetProductsAsync()
        {
            return _productRepository.GetAllAsync();
        }

        public Task<Product?> GetProductByIdAsync(int id)
        {
            if (id <= 0)
                return Task.FromResult<Product?>(null);

            return _productRepository.GetByIdAsync(id);
        }

        public async Task AddProductAsync(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);

            product.Name = product.Name.Trim();
            product.SKU = product.SKU.Trim();
            product.Barcode = product.Barcode?.Trim();

            product.StockCount = 0;
            product.WAC = 0m;
            product.IsActive = true;

            await _productRepository.AddAsync(product);
        }

        public async Task<bool> UpdateProductAsync(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);

            if (product.ProductId <= 0)
                return false;

            var existing = await _productRepository.GetByIdAsync(
                product.ProductId);

            if (existing == null)
                return false;

            // Update master data only.
            existing.Name = product.Name.Trim();
            existing.SKU = product.SKU.Trim();
            existing.Barcode = product.Barcode?.Trim();
            existing.CategoryId = product.CategoryId;
            existing.PreferredSupplierId = product.PreferredSupplierId;
            existing.Unit = product.Unit;
            existing.PurchasePrice = product.PurchasePrice;
            existing.SellingPrice = product.SellingPrice;
            existing.ReorderLevel = product.ReorderLevel;
            existing.IsExpiryTracked = product.IsExpiryTracked;
            existing.ImageUrl = product.ImageUrl;

            // Preserve StockCount, WAC and IsActive.

            await _productRepository.UpdateAsync(existing);

            return true;
        }

        public Task<bool> SetProductActiveAsync(
            int id,
            bool isActive)
        {
            if (id <= 0)
                return Task.FromResult(false);

            return _productRepository.SetActiveAsync(id, isActive);
        }

        // Delete means deactivate.
        public Task<bool> DeleteProductAsync(int id)
        {
            return SetProductActiveAsync(id, false);
        }

        public Task<bool> IsSkuExistsAsync(string sku)
        {
            if (string.IsNullOrWhiteSpace(sku))
                return Task.FromResult(false);

            return _productRepository.IsSkuExistsAsync(sku.Trim());
        }
    }
}
