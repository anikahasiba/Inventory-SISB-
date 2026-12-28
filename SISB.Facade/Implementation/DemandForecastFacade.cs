using Microsoft.Extensions.Options;
using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Entities.Forecasting;
using SISB.Facade.Interface;
using SISB.Framework.Time;

namespace SISB.Facade.Implementation
{
    public sealed class DemandForecastFacade : IDemandForecastFacade
    {
        private readonly IDemandForecastRepository _historyRepository;
        private readonly IForecastResultRepository _forecastRepository;
        private readonly ISisbMlClient _mlClient;
        private readonly DemandForecastOptions _options;

        public DemandForecastFacade(
            IDemandForecastRepository historyRepository,
            IForecastResultRepository forecastRepository,
            ISisbMlClient mlClient,
            IOptions<DemandForecastOptions> options)
        {
            _historyRepository = historyRepository;
            _forecastRepository = forecastRepository;
            _mlClient = mlClient;
            _options = options.Value;
        }

        public async Task<DemandForecastRunResult> GenerateForProductAsync(
            int productId, int horizon = 7, CancellationToken cancellationToken = default)
        {
            if (productId <= 0) throw new ArgumentOutOfRangeException(nameof(productId));
            if (horizon is < 1 or > 7)
                throw new ArgumentOutOfRangeException(nameof(horizon), "Forecast horizon must be 1–7 days.");
            if (_options.HistoryDays < 28)
                throw new InvalidOperationException("DemandForecasting:HistoryDays must be at least 28.");
            if (_options.KaggleStoreNumber is not (>= 1 and <= 54))
                throw new InvalidOperationException("Configure KaggleStoreNumber (1–54); it is not a SISB warehouse ID.");

            var todayBangladesh = DateOnly.FromDateTime(BangladeshTime.Today);
            var historyStart = todayBangladesh.AddDays(-_options.HistoryDays);
            var data = await _historyRepository.GetProductHistoryAsync(
                productId, _options.CategoryFamilyCodes, historyStart, todayBangladesh, cancellationToken);

            if (data == null)
                throw new KeyNotFoundException($"Active product {productId} was not found.");

            if (!_options.CategoryFamilyCodes.TryGetValue(data.CategoryId, out var familyCode))
                throw new InvalidOperationException(
                    $"SISB category '{data.CategoryName}' (CategoryId {data.CategoryId}) has no Kaggle family mapping.");
            if (familyCode is < 0 or > 32)
                throw new InvalidOperationException($"Invalid Kaggle family code {familyCode}.");
            if (data.FamilyDailySales.Count < 28)
                throw new InvalidOperationException("At least 28 days of category calendar history are required.");

            if (data.ProductSalesShareOfFamily < 0m || data.ProductSalesShareOfFamily > 1m)
                throw new InvalidOperationException("Calculated SKU sales share is outside the 0–1 range.");

            // The model's target is a store-family aggregate, not an individual SKU.
            // Use the mapped-family aggregate series then allocate each forecast day to this SKU.
            var request = new MlForecastRequest
            {
                ProductId = productId,
                StoreNbr = _options.KaggleStoreNumber.Value,
                FamilyCode = familyCode,
                ForecastStartDate = todayBangladesh,
                Horizon = horizon,
                History = data.FamilyDailySales.Select(x => new MlHistoryPoint
                {
                    Date = x.Date,
                    Sales = (double)x.Quantity
                }).ToList(),
                FutureOnpromotion = Enumerable.Repeat(0, horizon).ToList()
            };

            var response = await _mlClient.ForecastAsync(request, cancellationToken);
            var orderedResponse = response.Forecasts.OrderBy(x => x.Horizon).ToList();
            if (response.ProductId != productId ||
                orderedResponse.Count != horizon ||
                orderedResponse.Select(x => x.Horizon).Distinct().Count() != horizon ||
                orderedResponse.Select(x => x.Horizon).Where((value, index) => value != index + 1).Any())
            {
                throw new InvalidOperationException(
                    "ML response must match the requested product and contain exactly one row for every horizon.");
            }

            for (var index = 0; index < orderedResponse.Count; index++)
            {
                var expectedDate = todayBangladesh.AddDays(index);
                if (orderedResponse[index].ForecastDate != expectedDate ||
                    orderedResponse[index].PredictedQty < 0m)
                {
                    throw new InvalidOperationException("ML service returned an invalid forecast date or negative quantity.");
                }
            }

            if (response.ForecastStartDate != todayBangladesh)
                throw new InvalidOperationException("ML response forecast start date does not match the requested start date.");

            var confidence = data.ObservedSalesDays >= 60 ? ConfidenceLevel.High
                : data.ObservedSalesDays >= 28 ? ConfidenceLevel.Medium : ConfidenceLevel.Low;

            var generatedAt = DateTime.UtcNow;
            var entities = orderedResponse.Select(day =>
            {
                var skuPrediction = day.PredictedQty * data.ProductSalesShareOfFamily;

                return new ForecastResult
                {
                    ProductId = productId,
                    GeneratedAt = generatedAt,
                    Horizon = day.Horizon,
                    PredictedQty = decimal.Round(skuPrediction, 3),
                    Method = ForecastMethod.XGBoost,
                    Confidence = confidence
                };
            }).ToList();

            await _forecastRepository.AddRangeAsync(entities);
            var dates = orderedResponse.ToDictionary(x => x.Horizon, x => x.ForecastDate);

            return new DemandForecastRunResult
            {
                ProductId = data.ProductId,
                ProductName = data.ProductName,
                CategoryName = data.CategoryName,
                ModelName = response.ModelName,
                ModelVersion = response.ModelVersion,
                GeneratedAtUtc = response.GeneratedAtUtc,
                Confidence = confidence.ToString(),
                Forecasts = entities.OrderBy(x => x.Horizon).Select(entity => new DemandForecastRunDay
                {
                    ForecastResultId = entity.ForecastResultId,
                    Horizon = entity.Horizon,
                    ForecastDate = dates[entity.Horizon],
                    PredictedQty = entity.PredictedQty
                }).ToList()
            };
        }
    }
}
