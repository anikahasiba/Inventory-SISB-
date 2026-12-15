using SISB.Entities.Forecasting;

namespace SISB.Facade.Interface
{
    public interface ISmartReorderFacade
    {
        Task<SmartReorderRefreshResult> RefreshSuggestionsAsync(CancellationToken cancellationToken = default);
        Task<List<SmartReorderDashboardItem>> GetDashboardItemsAsync(CancellationToken cancellationToken = default);
        Task<bool> DismissSuggestionAsync(int suggestionId, CancellationToken cancellationToken = default);
        Task<bool> AssignSupplierAsync(int suggestionId, int supplierId, CancellationToken cancellationToken = default);
        Task<SmartReorderDraftResult> CreateDraftPurchaseOrdersAsync(
            IReadOnlyCollection<int> suggestionIds,
            string createdBy,
            CancellationToken cancellationToken = default);
    }
}
