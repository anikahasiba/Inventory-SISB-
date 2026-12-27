using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.ViewModels.Stock
{
    public class StockCountViewModel
    {
        public int StockCountId { get; set; }

        public string CountNumber { get; set; } = string.Empty;

        public List<StockCountLineViewModel> Items { get; set; } = new();
    }

    public class StockCountLineViewModel
    {
        public int ProductId { get; set; }

        public string ProductName { get; set; } = string.Empty;

        public decimal SystemQuantity { get; set; }

        [Range(typeof(decimal), "0", "2147483647", ErrorMessage = "Counted quantity cannot be negative or exceed the supported limit.")]
        public decimal CountedQuantity { get; set; }
    }
}