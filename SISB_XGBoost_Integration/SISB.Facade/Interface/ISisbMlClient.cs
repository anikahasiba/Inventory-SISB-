using SISB.Entities.Forecasting;

namespace SISB.Facade.Interface
{
    public interface ISisbMlClient
    {
        Task<MlForecastResponse> ForecastAsync(
            MlForecastRequest request,
            CancellationToken cancellationToken = default);
    }
}
