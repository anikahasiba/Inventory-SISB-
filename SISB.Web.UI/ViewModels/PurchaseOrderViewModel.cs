using System.ComponentModel.DataAnnotations;
using SISB.Web.UI.Validation;

namespace SISB.Web.UI.ViewModels
{
    public class PurchaseOrderViewModel
    {
        public int PurchaseOrderId { get; set; }

        public string? PoNumber { get; set; }

        [Required(ErrorMessage = "Please select a supplier.")]
        [Range(1, int.MaxValue)]
        public int SupplierId { get; set; }

        [Required(ErrorMessage = "Expected delivery date is required.")]
        [NotBeforeBangladeshToday(ErrorMessage = "Expected delivery date cannot be in the past.")]
        public DateOnly? ExpectedDate { get; set; }

        public string? ActionType { get; set; }

        public List<PurchaseOrderItemViewModel> Items { get; set; }
            = new();
    }

    public class PurchaseOrderItemViewModel
    {
        public int PurchaseOrderItemId { get; set; }

        [Required]
        [Range(1, int.MaxValue)]
        public int ProductId { get; set; }

        [Range(typeof(decimal), "0.001", "999999999")]
        public decimal QtyOrdered { get; set; }

        [Range(typeof(decimal), "0.01", "999999999")]
        public decimal UnitCost { get; set; }
    }
}