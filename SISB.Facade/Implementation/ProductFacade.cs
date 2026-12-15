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
            await _productRepository.AddAsync(product);
        }

        public async Task<bool> UpdateProductAsync(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);

            try
            {
                await _productRepository.UpdateAsync(product);
                return true;
            }
            catch (KeyNotFoundException)
            {
                return false;
            }
        }

        public Task<bool> SetProductActiveAsync(int id, bool isActive)
            => _productRepository.SetActiveAsync(id, isActive);

        public async Task<bool> DeleteProductAsync(int id)
        {
            var existing = await _productRepository.GetByIdAsync(id);
            if (existing == null)
                return false;

            await _productRepository.DeleteAsync(id);
            return true;
        }

        public Task<bool> IsSkuExistsAsync(string sku)
        {
            if (string.IsNullOrWhiteSpace(sku))
                return Task.FromResult(false);

            return _productRepository.IsSkuExistsAsync(sku.Trim());
        }
    }
}