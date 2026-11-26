using SISB.Entities;

namespace SISB.Web.UI.ViewModels.Stock
{
    public class StockAdjustmentIndexViewModel
    {
        public List<StockAdjustment> Adjustments { get; set; } = new();

        public string? Search { get; set; }
        public string? Status { get; set; }

        public int TotalRequests { get; set; }
        public int PendingCount { get; set; }
        public int ApprovedCount { get; set; }
        public int RejectedCount { get; set; }

        public bool CanApprove { get; set; }
    }
}