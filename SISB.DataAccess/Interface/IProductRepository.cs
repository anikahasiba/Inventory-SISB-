
using SISB.Entities;

namespace SISB.DataAccess.Interface
{
    public interface IProductRepository
    {
        Task<List<Product>> GetAllAsync();

        Task<Product?> GetByIdAsync(int id);

        Task AddAsync(Product product);

        Task UpdateAsync(Product product);

        Task<bool> SetActiveAsync(int id, bool isActive);

        Task DeleteAsync(int id);

        Task<bool> IsNameExistsAsync(string name, int? excludeProductId = null);

        Task<bool> IsSkuExistsAsync(string sku);

        Task<bool> IsBarcodeExistsAsync(string barcode);
    }
}
