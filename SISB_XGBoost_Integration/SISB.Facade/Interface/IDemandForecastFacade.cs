using SISB.Entities.Forecasting;

namespace SISB.Facade.Interface
{
    public interface IDemandForecastFacade
    {
        Task<DemandForecastRunResult> GenerateForProductAsync(
            int productId,
            int horizon = 7,
            CancellationToken cancellationToken = default);
    }
}
