using SISB.Entities;
using SISB.Entities.Forecasting;

namespace SISB.DataAccess.Interface
{
    public interface ISmartReorderRepository
    {
        Task<List<SmartReorderProductState>> GetActiveProductsAsync(CancellationToken cancellationToken = default);
        Task<List<SmartReorderDashboardItem>> GetDashboardItemsAsync(CancellationToken cancellationToken = default);
        Task<bool> UpsertAutoSuggestionAsync(ReorderSuggestion suggestion, CancellationToken cancellationToken = default);
        Task UpdateProductReorderLevelAsync(int productId, decimal reorderLevel, CancellationToken cancellationToken = default);
        Task<bool> RemoveOpenAutoSuggestionAsync(int productId, CancellationToken cancellationToken = default);
        Task<bool> DismissSuggestionAsync(int suggestionId, CancellationToken cancellationToken = default);
        Task<bool> AssignSupplierAsync(int suggestionId, int supplierId, CancellationToken cancellationToken = default);
        Task<SmartReorderDraftResult> CreateDraftPurchaseOrdersAsync(
            IReadOnlyCollection<int> suggestionIds,
            string createdBy,
            CancellationToken cancellationToken = default);
    }
}
