namespace SISB.Entities.Forecasting
{
    public sealed class DemandForecastOptions
    {
        public string ApiBaseUrl { get; set; } = "http://127.0.0.1:8000/";
        public int? KaggleStoreNumber { get; set; }
        public int HistoryDays { get; set; } = 90;
        public Dictionary<int, int> CategoryFamilyCodes { get; set; } = new();
        public int DefaultLeadTimeDays { get; set; } = 7;
        public decimal SafetyStockDays { get; set; } = 2m;
        public int RefreshIntervalHours { get; set; } = 6;
    }
}
