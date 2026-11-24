
namespace SISB.Web.UI.ViewModels.Dashboard
{
    public class DashboardViewModel
    {
        public decimal TodaySales { get; set; }
        public decimal TodayProfit { get; set; }

        public int LowStockCount { get; set; }
        public int OutOfStockCount { get; set; }

        public decimal StockValue { get; set; }

        public int ExpiringSoonCount { get; set; }
        public int DeadStockCount { get; set; }

        public List<string> SalesChartLabels { get; set; } = new();
        public List<decimal> SalesChartValues { get; set; } = new();

        public List<TopSellingProductViewModel> TopProducts { get; set; } = new();
        public List<RecentSaleViewModel> RecentSales { get; set; } = new();
        public List<ReorderSuggestionViewModel> ReorderSuggestions { get; set; } = new();
    }

    public class TopSellingProductViewModel
    {
        public string ProductName { get; set; } = string.Empty;
        public string SKU { get; set; } = string.Empty;
        public decimal QuantitySold { get; set; }
        public decimal Revenue { get; set; }
        public string Unit { get; set; } = string.Empty;
    }

    public class RecentSaleViewModel
    {
        public string InvoiceNo { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public decimal PaidAmount { get; set; }
        public DateTime SaleDate { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
    }

    public class ReorderSuggestionViewModel
    {
        public string ProductName { get; set; } = string.Empty;
        public string SKU { get; set; } = string.Empty;
        public int CurrentStock { get; set; }
        public decimal SuggestedQty { get; set; }
        public decimal DaysOfStockLeft { get; set; }
    }
}
