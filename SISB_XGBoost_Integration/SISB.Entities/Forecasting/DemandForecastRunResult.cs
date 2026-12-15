namespace SISB.Entities.Forecasting
{
    public sealed class DemandForecastRunResult
    {
        public int ProductId { get; set; }
        public string ProductName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string ModelName { get; set; } = string.Empty;
        public string ModelVersion { get; set; } = string.Empty;
        public DateTime GeneratedAtUtc { get; set; }
        public string Confidence { get; set; } = string.Empty;
        public List<DemandForecastRunDay> Forecasts { get; set; } = new();
    }

    public sealed class DemandForecastRunDay
    {
        public int ForecastResultId { get; set; }
        public int Horizon { get; set; }
        public DateOnly ForecastDate { get; set; }
        public decimal PredictedQty { get; set; }
    }
}
