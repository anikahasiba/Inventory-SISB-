using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.ViewModels.Stock
{
    public class StockAdjustmentViewModel
    {
        public int StockAdjustmentId { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Select a product.")]
        public int ProductId { get; set; }

        [Required]
        [RegularExpression("^(Increase|Decrease)$", ErrorMessage = "Select Increase or Decrease.")]
        public string Direction { get; set; } = "Decrease";

        [Required]
        [Range(1, int.MaxValue, ErrorMessage = "Quantity must be at least 1.")]
        public decimal Quantity { get; set; }

        [Required]
        [StringLength(500)]
        public string Reason { get; set; } = string.Empty;
    }
}