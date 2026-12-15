using Microsoft.Extensions.Options;
using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Entities.Forecasting;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public sealed class SmartReorderFacade : ISmartReorderFacade
    {
        // The worker and manual Refresh button can run in the same web process.
        // Serialize refreshes to prevent duplicate open suggestions and duplicate
        // forecast writes when both triggers fire together.
        private static readonly SemaphoreSlim RefreshGate = new(1, 1);

        private readonly ISmartReorderRepository _repository;
        private readonly IDemandForecastFacade _forecastFacade;
        private readonly DemandForecastOptions _options;

        public SmartReorderFacade(
            ISmartReorderRepository repository,
            IDemandForecastFacade forecastFacade,
            IOptions<DemandForecastOptions> options)
        {
            _repository = repository;
            _forecastFacade = forecastFacade;
            _options = options.Value;
        }

        public async Task<SmartReorderRefreshResult> RefreshSuggestionsAsync(
            CancellationToken cancellationToken = default)
        {
            await RefreshGate.WaitAsync(cancellationToken);
            try
            {
                var result = new SmartReorderRefreshResult();

                if (_options.KaggleStoreNumber is not (>= 1 and <= 54))
            {
                result.Warnings.Add("Set DemandForecasting:KaggleStoreNumber to a Kaggle store number from 1 to 54.");
                return result;
            }

            if (_options.HistoryDays < 28)
            {
                result.Warnings.Add("DemandForecasting:HistoryDays must be at least 28.");
                return result;
            }

            var products = await _repository.GetActiveProductsAsync(cancellationToken);
            var missingCategories = new HashSet<int>();

            foreach (var product in products)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!_options.CategoryFamilyCodes.TryGetValue(product.CategoryId, out var familyCode) ||
                    familyCode is < 0 or > 32)
                {
                    result.ProductsSkipped++;
                    if (missingCategories.Add(product.CategoryId))
                    {
                        result.Warnings.Add(
                            $"Map SISB category '{product.CategoryName}' (CategoryId {product.CategoryId}) in DemandForecasting:CategoryFamilyCodes.");
                    }
                    continue;
                }

                try
                {
                    var forecast = await _forecastFacade.GenerateForProductAsync(
                        product.ProductId, 7, cancellationToken);

                    var predictions = forecast.Forecasts
                        .OrderBy(x => x.Horizon)
                        .Select(x => Math.Max(0m, x.PredictedQty))
                        .ToList();

                    if (predictions.Count != 7)
                        throw new InvalidOperationException("The model did not return exactly seven forecast days.");

                    var nextSevenDaysDemand = predictions.Sum();
                    var averageDailyDemand = nextSevenDaysDemand / 7m;

                    if (averageDailyDemand <= 0m)
                    {
                        if (await _repository.RemoveOpenAutoSuggestionAsync(product.ProductId, cancellationToken))
                            result.SuggestionsRemoved++;
                        result.ProductsEvaluated++;
                        continue;
                    }

                    var leadTimeDays = product.SupplierLeadTimeDays > 0
                        ? product.SupplierLeadTimeDays
                        : Math.Max(1, _options.DefaultLeadTimeDays);

                    var modeledLeadDays = Math.Min(leadTimeDays, 7);
                    var leadTimeDemand = predictions.Take(modeledLeadDays).Sum();

                    if (leadTimeDays > 7)
                        leadTimeDemand += averageDailyDemand * (leadTimeDays - 7);

                    var safetyStock = averageDailyDemand * Math.Max(0m, _options.SafetyStockDays);
                    var reorderPoint = leadTimeDemand + safetyStock;
                    var inventoryPosition = product.CurrentStock + product.IncomingQuantity;
                    var daysOfStockLeft = product.CurrentStock / averageDailyDemand;

                    if (inventoryPosition <= reorderPoint)
                    {
                        var suggestedQuantity = decimal.Ceiling(
                            leadTimeDemand + nextSevenDaysDemand + safetyStock - inventoryPosition);

                        if (suggestedQuantity > 0m)
                        {
                            var suggestion = new ReorderSuggestion
                            {
                                ProductId = product.ProductId,
                                SupplierId = product.SupplierId,
                                SuggestedQty = suggestedQuantity,
                                ROP = decimal.Round(reorderPoint, 3),
                                DaysOfStockLeft = decimal.Round(daysOfStockLeft, 2),
                                Status = ReorderSuggestionStatus.Open,
                                GeneratedAt = DateTime.UtcNow,
                                IsAutoGenerated = true
                            };

                            if (await _repository.UpsertAutoSuggestionAsync(suggestion, cancellationToken))
                                result.SuggestionsUpserted++;
                        }
                    }
                    else
                    {
                        if (await _repository.RemoveOpenAutoSuggestionAsync(product.ProductId, cancellationToken))
                            result.SuggestionsRemoved++;
                    }

                    result.ProductsEvaluated++;
                }
                catch (HttpRequestException ex)
                {
                    result.ProductsSkipped++;
                    result.Warnings.Add($"ML API unavailable or rejected ProductId {product.ProductId}: {ex.Message}");
                    break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    result.ProductsSkipped++;
                    result.Warnings.Add($"Product '{product.ProductName}' was skipped: {ex.Message}");
                }
            }

                return result;
            }
            finally
            {
                RefreshGate.Release();
            }
        }

        public Task<List<SmartReorderDashboardItem>> GetDashboardItemsAsync(
            CancellationToken cancellationToken = default) =>
            _repository.GetDashboardItemsAsync(cancellationToken);

        public Task<bool> DismissSuggestionAsync(
            int suggestionId,
            CancellationToken cancellationToken = default) =>
            _repository.DismissSuggestionAsync(suggestionId, cancellationToken);

        public Task<bool> AssignSupplierAsync(
            int suggestionId,
            int supplierId,
            CancellationToken cancellationToken = default) =>
            _repository.AssignSupplierAsync(suggestionId, supplierId, cancellationToken);

        public Task<SmartReorderDraftResult> CreateDraftPurchaseOrdersAsync(
            IReadOnlyCollection<int> suggestionIds,
            string createdBy,
            CancellationToken cancellationToken = default) =>
            _repository.CreateDraftPurchaseOrdersAsync(suggestionIds, createdBy, cancellationToken);
    }
}
