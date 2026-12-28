using SISB.Entities;

namespace SISB.DataAccess.Interface
{
    public interface ISaleReturnRepository
    {
        Task<List<SaleReturn>> GetAllAsync();
        Task<SaleReturn?> GetByIdAsync(int id);
        Task<Dictionary<int, decimal>> GetReturnedQuantitiesAsync(int saleId);
        Task<Dictionary<int, decimal>> GetReservedReturnQuantitiesAsync(int saleId);
        Task AddAsync(SaleReturn saleReturn);
        Task ApproveAsync(int id, string managerId);
        Task RejectAsync(int id, string managerId, string rejectionReason);
        Task UpdateAsync(SaleReturn saleReturn);
        Task DeleteAsync(int id);
    }
}
