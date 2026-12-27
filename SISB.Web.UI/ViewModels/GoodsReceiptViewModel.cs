using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.ViewModels
{
    public class GoodsReceiptViewModel
    {
        public int PurchaseOrderId { get; set; }

        public string PoNumber { get; set; } = "";
        public string SupplierName { get; set; } = "";

        [StringLength(500)]
        public string? Notes { get; set; }

        public List<GoodsReceiptItemViewModel> Items { get; set; } = new();
    }

    public class GoodsReceiptItemViewModel
    {
        public int PurchaseOrderItemId { get; set; }
        public int ProductId { get; set; }

        public string ProductName { get; set; } = "";
        public string SKU { get; set; } = "";
        public string Unit { get; set; } = "";

        public decimal QtyOrdered { get; set; }
        public decimal QtyPreviouslyReceived { get; set; }

        [Range(typeof(decimal), "0", "2147483647", ErrorMessage = "Received quantity cannot be negative or exceed the supported limit.")]
        public decimal QuantityReceived { get; set; }

        public decimal UnitCost { get; set; }
    }
}