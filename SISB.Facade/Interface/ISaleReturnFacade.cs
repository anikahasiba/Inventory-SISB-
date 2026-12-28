using SISB.Entities;

namespace SISB.Facade.Interface
{
    public interface ISaleReturnFacade
    {
        Task<List<SaleReturn>> GetSaleReturnsAsync();
        Task<SaleReturn?> GetSaleReturnByIdAsync(int id);
        Task<Dictionary<int, decimal>> GetReturnedQuantitiesAsync(int saleId);
        Task<Dictionary<int, decimal>> GetReservedReturnQuantitiesAsync(int saleId);
        Task AddSaleReturnAsync(SaleReturn saleReturn);
        Task ApproveSaleReturnAsync(int id, string managerId);
        Task RejectSaleReturnAsync(int id, string managerId, string reason);
        Task<bool> UpdateSaleReturnAsync(SaleReturn saleReturn);
        Task<bool> DeleteSaleReturnAsync(int id);
    }
}
