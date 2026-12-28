
namespace SISB.Web.UI.ViewModels.Report
{
    public class ReportViewModel
    {
        public string ReportType { get; set; } = "sales";

        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }

        public string Search { get; set; } = string.Empty;

        public int TotalRecords { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal SecondaryAmount { get; set; }
        public decimal ThirdAmount { get; set; }

        public List<ReportRowViewModel> Rows { get; set; } = new();
    }

    public class ReportRowViewModel
    {
        public string Reference { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string SalesStaffName { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime Date { get; set; }

        public decimal Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal Cost { get; set; }
        public decimal Amount { get; set; }
        public decimal Balance { get; set; }
    }
}
