using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.ViewModels.Stock
{
    public class StockAdjustmentViewModel
    {
        public int StockAdjustmentId { get; set; }

        [Required]
        [Range(1, int.MaxValue, ErrorMessage = "Select a valid product.")]
        public int ProductId { get; set; }

        [Required]
        [RegularExpression("^(Increase|Decrease)$", ErrorMessage = "Select a valid stock adjustment direction.")]
        public string Direction { get; set; } = "Decrease";

        [Required]
        [Range(typeof(decimal), "1", "2147483647", ErrorMessage = "Quantity must be a positive whole number.")]
        public decimal Quantity { get; set; }

        [Required]
        [StringLength(500)]
        public string Reason { get; set; } = string.Empty;
    }
}