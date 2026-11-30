using SISB.Entities;

namespace SISB.DataAccess.Interface
{
    public interface ISaleReturnRepository
    {
        Task<List<SaleReturn>> GetAllAsync();
        Task<SaleReturn?> GetByIdAsync(int id);
        Task<Dictionary<int, decimal>> GetReturnedQuantitiesAsync(int saleId);
        Task AddAsync(SaleReturn saleReturn);
        Task UpdateAsync(SaleReturn saleReturn);
        Task DeleteAsync(int id);
    }
}
