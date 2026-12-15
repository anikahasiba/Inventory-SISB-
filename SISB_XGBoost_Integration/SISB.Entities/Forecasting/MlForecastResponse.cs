namespace SISB.Entities.Forecasting
{
    public sealed class MlForecastResponse
    {
        public int ProductId { get; set; }
        public string ModelName { get; set; } = string.Empty;
        public string ModelVersion { get; set; } = string.Empty;
        public DateTime GeneratedAtUtc { get; set; }
        public DateOnly ForecastStartDate { get; set; }
        public List<MlForecastDay> Forecasts { get; set; } = new();
    }

    public sealed class MlForecastDay
    {
        public int Horizon { get; set; }
        public DateOnly ForecastDate { get; set; }
        public decimal PredictedQty { get; set; }
    }
}
