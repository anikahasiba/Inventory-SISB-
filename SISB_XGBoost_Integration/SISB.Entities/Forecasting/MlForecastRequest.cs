namespace SISB.Entities.Forecasting
{
    public sealed class MlForecastRequest
    {
        public int ProductId { get; set; }
        public int StoreNbr { get; set; }
        public int FamilyCode { get; set; }
        public DateOnly ForecastStartDate { get; set; }
        public int Horizon { get; set; }
        public List<MlHistoryPoint> History { get; set; } = new();
        public List<int>? FutureOnpromotion { get; set; }
    }
}
