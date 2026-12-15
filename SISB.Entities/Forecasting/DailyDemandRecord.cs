namespace SISB.Entities.Forecasting
{
    public sealed class DailyDemandRecord
    {
        public DateOnly Date { get; set; }
        public decimal Quantity { get; set; }
    }
}
