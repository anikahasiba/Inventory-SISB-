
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

            // Insert first so SQL Server assigns the permanent ProductId.
            // The temporary SKU satisfies the required/unique database column.
            product.SKU = $"TMP-{Guid.NewGuid():N}";
            product.Barcode = null;
            product.StockCount = 0;
            product.WAC = 0m;
            product.IsActive = true;

            await _productRepository.AddAsync(product);

            // Stable, human-readable SKU and an EAN-13 internal-use barcode.
            product.SKU = $"SISB-{product.ProductId:D6}-{Guid.NewGuid():N}"[..18].ToUpperInvariant();
            product.Barcode = GenerateInternalEan13(product.ProductId);
            await _productRepository.UpdateAsync(product);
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

        private static string GenerateInternalEan13(int productId)
        {
            // 200 is the GS1 prefix range commonly reserved for restricted-circulation
            // numbers; this value is for internal SISB use, not retail GS1 registration.
            var body = $"200{productId:D9}";
            var weightedSum = 0;

            for (var i = 0; i < body.Length; i++)
            {
                var digit = body[i] - '0';
                weightedSum += digit * (i % 2 == 0 ? 1 : 3);
            }

            var checkDigit = (10 - weightedSum % 10) % 10;
            return body + checkDigit;
        }

        public Task<bool> IsSkuExistsAsync(string sku)
        {
            if (string.IsNullOrWhiteSpace(sku))
                return Task.FromResult(false);

            return _productRepository.IsSkuExistsAsync(sku.Trim());
        }
    }
}
