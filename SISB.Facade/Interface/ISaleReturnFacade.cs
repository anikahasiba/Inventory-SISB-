using SISB.Entities;

namespace SISB.Facade.Interface
{
    public interface ISaleReturnFacade
    {
        Task<List<SaleReturn>> GetSaleReturnsAsync();
        Task<SaleReturn?> GetSaleReturnByIdAsync(int id);
        Task<Dictionary<int, decimal>> GetReturnedQuantitiesAsync(int saleId);
        Task AddSaleReturnAsync(SaleReturn saleReturn);
        Task<bool> UpdateSaleReturnAsync(SaleReturn saleReturn);
        Task<bool> DeleteSaleReturnAsync(int id);
    }
}
