using Microsoft.Extensions.Options;
using SISB.Entities.Forecasting;
using SISB.Facade.Interface;

namespace SISB.Web.Service.Services
{
    public sealed class SmartReorderBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<SmartReorderBackgroundService> _logger;
        private readonly DemandForecastOptions _options;

        public SmartReorderBackgroundService(
            IServiceScopeFactory scopeFactory,
            IOptions<DemandForecastOptions> options,
            ILogger<SmartReorderBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var retrySoon = false;

                try
                {
                    await using var scope = _scopeFactory.CreateAsyncScope();
                    var facade = scope.ServiceProvider.GetRequiredService<ISmartReorderFacade>();
                    var result = await facade.RefreshSuggestionsAsync(stoppingToken);

                    _logger.LogInformation(
                        "Automatic smart reorder check completed. Evaluated {Evaluated}, updated {Updated}, removed {Removed}, skipped {Skipped}.",
                        result.ProductsEvaluated,
                        result.SuggestionsUpserted,
                        result.SuggestionsRemoved,
                        result.ProductsSkipped);

                    foreach (var warning in result.Warnings)
                        _logger.LogWarning("Smart reorder: {Warning}", warning);

                    retrySoon = result.ProductsEvaluated == 0 &&
                                (result.ProductsSkipped > 0 || result.Warnings.Count > 0);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    retrySoon = true;
                    _logger.LogError(ex, "Automatic smart reorder refresh failed.");
                }

                var delay = retrySoon
                    ? TimeSpan.FromMinutes(15)
                    : TimeSpan.FromHours(Math.Clamp(_options.RefreshIntervalHours, 1, 24));

                try
                {
                    await Task.Delay(delay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }
}
