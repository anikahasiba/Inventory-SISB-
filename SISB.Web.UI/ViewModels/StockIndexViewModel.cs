using SISB.Entities;

namespace SISB.Web.UI.ViewModels.Stock
{
    public class StockIndexViewModel
    {
        public List<Product> Products { get; set; } = new();
        public List<StockMovement> Movements { get; set; } = new();
        public List<StockAdjustment> Adjustments { get; set; } = new();
        public List<StockCount> StockCounts { get; set; } = new();

        public decimal TotalStockValue { get; set; }
        public int LowStockCount { get; set; }
        public int OutOfStockCount { get; set; }
        public int PendingAdjustmentCount { get; set; }
        public int PendingCountCount { get; set; }

        public bool CanApprove { get; set; }
        public bool CanManageCounts { get; set; }
        public string CurrentUserId { get; set; } = string.Empty;
    }
}