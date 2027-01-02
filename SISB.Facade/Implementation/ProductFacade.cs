
using System.Security.Cryptography;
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

        public Task<bool> IsProductNameExistsAsync(string name, int? excludeProductId = null)
        {
            if (string.IsNullOrWhiteSpace(name))
                return Task.FromResult(false);

            return _productRepository.IsNameExistsAsync(name.Trim(), excludeProductId);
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

            // Generate both identifiers before the INSERT so the product is saved
            // once, with its final SKU and barcode (no temporary identifier/update).
            do
            {
                product.SKU = GenerateSku();
            }
            while (await _productRepository.IsSkuExistsAsync(product.SKU));

            string barcode;
            do
            {
                barcode = GenerateInternalEan13();
            }
            while (await _productRepository.IsBarcodeExistsAsync(barcode));

            product.Barcode = barcode;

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

        private static string GenerateSku()
        {
            // SISB- plus 13 hexadecimal characters; the database unique index
            // remains the final protection against a duplicate identifier.
            return $"SISB-{Guid.NewGuid():N}"[..18].ToUpperInvariant();
        }

        private static string GenerateInternalEan13()
        {
            // EAN-13 restricted-circulation prefix for internal inventory use.
            // Ten cryptographically generated digits provide a large barcode space.
            var randomNumber = ((long)RandomNumberGenerator.GetInt32(0, 100000) * 100000L)
                               + RandomNumberGenerator.GetInt32(0, 100000);
            var body = $"20{randomNumber:D10}";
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
