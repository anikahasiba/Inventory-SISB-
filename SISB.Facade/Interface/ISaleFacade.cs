using SISB.Entities;

namespace SISB.Facade.Interface
{
    public interface ISaleFacade
    {
        Task<List<Sale>> GetSalesAsync();
        Task<Sale?> GetSaleByIdAsync(int id);
        Task AddSaleAsync(Sale sale);
        Task AddPendingOnlineSaleAsync(Sale sale);
        Task<bool> ConfirmOnlinePaymentAsync(string tranId, string validationId, string? bankTranId, string? cardType);
        Task MarkOnlinePaymentFailedAsync(string tranId, string status);
        Task<bool> UpdateSaleAsync(Sale sale);
        Task<bool> DeleteSaleAsync(int id);
    }
}
