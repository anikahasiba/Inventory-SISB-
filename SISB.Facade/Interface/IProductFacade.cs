
using SISB.Entities;

namespace SISB.Facade.Interface
{
    public interface IProductFacade
    {
        Task<List<Product>> GetProductsAsync();

        Task<Product?> GetProductByIdAsync(int id);

        Task AddProductAsync(Product product);

        Task<bool> UpdateProductAsync(Product product);

        Task<bool> SetProductActiveAsync(int id, bool isActive);

        Task<bool> DeleteProductAsync(int id);
        Task<bool> IsProductNameExistsAsync(string name, int? excludeProductId = null);

        Task<bool> IsSkuExistsAsync(string sku);
    }
}
