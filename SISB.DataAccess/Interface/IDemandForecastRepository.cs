using SISB.Entities.Forecasting;

namespace SISB.DataAccess.Interface
{
    public interface IDemandForecastRepository
    {
        Task<ProductForecastHistoryData?> GetProductHistoryAsync(
            int productId,
            IReadOnlyDictionary<int, int> categoryFamilyCodes,
            DateOnly fromDate,
            DateOnly toDateExclusive,
            CancellationToken cancellationToken = default);
    }
}
