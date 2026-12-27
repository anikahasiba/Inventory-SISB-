using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SISB.Entities
{
    public class PurchaseOrderItem
    {
        [Key]
        public int PurchaseOrderItemId { get; set; }

        public int PurchaseOrderId { get; set; }
        public int ProductId { get; set; }

        [Range(typeof(decimal), "0.001", "999999999", ErrorMessage = "Ordered quantity must be greater than zero.")]
        [Column(TypeName = "decimal(18, 3)")]
        public decimal QtyOrdered { get; set; }

        [Range(typeof(decimal), "0", "999999999", ErrorMessage = "Received quantity cannot be negative.")]
        [Column(TypeName = "decimal(18, 3)")]
        public decimal QtyReceived { get; set; } = 0m;

        [Column(TypeName = "decimal(18, 2)")]
        public decimal UnitCost { get; set; }

        [ForeignKey(nameof(PurchaseOrderId))]
        public virtual PurchaseOrder PurchaseOrder { get; set; } = null!;

        [ForeignKey(nameof(ProductId))]
        public virtual Product Product { get; set; } = null!;

        public virtual ICollection<GoodsReceiptItem> GoodsReceiptItems { get; set; } = new List<GoodsReceiptItem>();
    }
}
