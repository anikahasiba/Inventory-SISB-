namespace SISB.Entities.Forecasting
{
    public sealed class MlHistoryPoint
    {
        public DateOnly Date { get; set; }
        public double Sales { get; set; }
    }
}
