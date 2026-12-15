namespace SISB.Entities.Forecasting
{
    public sealed class ProductForecastHistoryData
    {
        public int ProductId { get; set; }
        public string ProductName { get; set; } = string.Empty;
        public int CategoryId { get; set; }
        public string CategoryName { get; set; } = string.Empty;
        public int CurrentStock { get; set; }
        public int ObservedSalesDays { get; set; }
        public decimal ProductSalesShareOfFamily { get; set; }
        public List<DailyDemandRecord> DailySales { get; set; } = new();
        public List<DailyDemandRecord> FamilyDailySales { get; set; } = new();
    }
}
