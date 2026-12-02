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

        public Task<List<Product>> GetProductsAsync() =>
            _productRepository.GetAllAsync();

        public Task<Product?> GetProductByIdAsync(int id) =>
            id <= 0 ? Task.FromResult<Product?>(null) : _productRepository.GetByIdAsync(id);

        public async Task AddProductAsync(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);
            product.Name = product.Name.Trim();
            product.SKU = product.SKU.Trim();
            product.Barcode = product.Barcode?.Trim();
            product.StockCount = 0;
            product.WAC = 0m;
            await _productRepository.AddAsync(product);
        }

        public async Task<bool> UpdateProductAsync(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);
            if (product.ProductId <= 0) return false;

            var existing = await _productRepository.GetByIdAsync(product.ProductId);
            if (existing == null) return false;

            // Only editable master-data fields are copied. Stock and WAC are ledger-derived.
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

            await _productRepository.UpdateAsync(existing);
            return true;
        }

        public async Task<bool> SetProductActiveAsync(int id, bool isActive)
        {
            var existing = await _productRepository.GetByIdAsync(id);
            if (existing == null) return false;
            existing.IsActive = isActive;
            await _productRepository.UpdateAsync(existing);
            return true;
        }

        // Retained for compatibility with existing callers; delete means deactivate.
        public Task<bool> DeleteProductAsync(int id) =>
            SetProductActiveAsync(id, false);

        public Task<bool> IsSkuExistsAsync(string sku) =>
            string.IsNullOrWhiteSpace(sku)
                ? Task.FromResult(false)
                : _productRepository.IsSkuExistsAsync(sku.Trim());
    }
}
