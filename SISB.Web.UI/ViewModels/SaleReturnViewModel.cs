using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.ViewModels
{
    public sealed class SaleReturnCreateViewModel
    {
        public int SaleId { get; set; }
        public string InvoiceNo { get; set; } = "";

        [Required, StringLength(500, MinimumLength = 10,
            ErrorMessage = "Provide a valid reason between 10 and 500 characters.")]
        public string Reason { get; set; } = "";

        public List<SaleReturnLineViewModel> Items { get; set; } = new();
    }

    public sealed class SaleReturnLineViewModel
    {
        public int SaleItemId { get; set; }
        public string ProductName { get; set; } = "";
        public string SKU { get; set; } = "";
        public string Unit { get; set; } = "";
        public decimal SoldQuantity { get; set; }
        public decimal ReservedQuantity { get; set; }
        public decimal RemainingQuantity { get; set; }

        [Range(typeof(decimal), "0", "2147483647",
            ErrorMessage = "Return quantity must be zero or greater and within the supported limit.")]
        public decimal Quantity { get; set; }
    }
}
