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
            => _productRepository.GetAllAsync();

        public Task<Product?> GetProductByIdAsync(int id)
            => _productRepository.GetByIdAsync(id);

        public async Task AddProductAsync(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);

            product.Name = product.Name.Trim();
            product.SKU = product.SKU.Trim().ToUpperInvariant();
            product.Barcode = string.IsNullOrWhiteSpace(product.Barcode)
                ? null
                : product.Barcode.Trim();

            if (string.IsNullOrWhiteSpace(product.SKU))
                throw new ArgumentException("Product SKU is required.", nameof(product));

            if (await _productRepository.IsSkuExistsAsync(product.SKU))
                throw new InvalidOperationException($"SKU '{product.SKU}' is already in use.");

            // Stock and weighted-average cost are ledger-controlled values.
            // Opening stock must be received through the goods-receipt workflow.
            product.StockCount = 0;
            product.WAC = 0;
            product.IsActive = true;

            await _productRepository.AddAsync(product);
        }

        public async Task<bool> UpdateProductAsync(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);

            if (product.ProductId <= 0)
                return false;

            var existing = await _productRepository.GetByIdAsync(product.ProductId);
            if (existing == null)
                return false;

            var sku = product.SKU.Trim().ToUpperInvariant();
            if (!string.Equals(existing.SKU, sku, StringComparison.OrdinalIgnoreCase) &&
                await _productRepository.IsSkuExistsAsync(sku))
            {
                throw new InvalidOperationException($"SKU '{sku}' is already in use.");
            }

            // Update editable master data only. Never accept stock, WAC or
            // navigation properties from a posted form.
            existing.Name = product.Name.Trim();
            existing.SKU = sku;
            existing.Barcode = string.IsNullOrWhiteSpace(product.Barcode)
                ? null
                : product.Barcode.Trim();
            existing.CategoryId = product.CategoryId;
            existing.PreferredSupplierId = product.PreferredSupplierId;
            existing.Unit = product.Unit.Trim();
            existing.PurchasePrice = product.PurchasePrice;
            existing.SellingPrice = product.SellingPrice;
            existing.ReorderLevel = product.ReorderLevel;
            existing.IsExpiryTracked = product.IsExpiryTracked;
            existing.IsActive = product.IsActive;
            existing.ImageUrl = string.IsNullOrWhiteSpace(product.ImageUrl)
                ? null
                : product.ImageUrl.Trim();

            await _productRepository.UpdateAsync(existing);
            return true;
        }

        public async Task<bool> DeleteProductAsync(int id)
        {
            var existing = await _productRepository.GetByIdAsync(id);
            if (existing == null)
                return false;

            if (existing.StockCount != 0)
                throw new InvalidOperationException(
                    "Products with remaining stock cannot be deleted.");

            // Products with transaction history are retained as inactive records.
            existing.IsActive = false;
            await _productRepository.UpdateAsync(existing);
            return true;
        }

        public Task<bool> IsSkuExistsAsync(string sku)
        {
            if (string.IsNullOrWhiteSpace(sku))
                return Task.FromResult(false);

            return _productRepository.IsSkuExistsAsync(sku.Trim().ToUpperInvariant());
        }
    }
}