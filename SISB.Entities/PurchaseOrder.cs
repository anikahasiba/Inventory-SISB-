using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SISB.Entities
{
    public class PurchaseOrder
    {
        [Key]
        public int PurchaseOrderId { get; set; }

        [Required, StringLength(50)]
        public string PoNumber { get; set; } = string.Empty;

        public int SupplierId { get; set; }
        public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;
        public DateTime OrderDate { get; set; } = DateTime.UtcNow;
        public DateOnly? ExpectedDate { get; set; }
        public DateTime? ReceivedDate { get; set; }

        // External supplier response is tracked separately from internal PO approval/GRN status.
        [StringLength(30)]
        public string SupplierResponseStatus { get; set; } = "Pending";
        [StringLength(500)]
        public string? SupplierResponseReason { get; set; }
        public DateTime? SupplierRespondedAt { get; set; }
        public DateTime? SupplierDispatchDate { get; set; }
        public DateOnly? SupplierExpectedArrivalDate { get; set; }
        [StringLength(100)]
        public string? SupplierDeliveryReference { get; set; }
        [StringLength(30)]
        public string? SupplierDeliveryStatus { get; set; }
        [StringLength(1000)]
        public string? SupplierDeliveryNotes { get; set; }

        [Column(TypeName = "decimal(18, 2)")]
        public decimal TotalAmount { get; set; }

        [Required]
        public string CreatedBy { get; set; } = string.Empty;

        [ForeignKey(nameof(SupplierId))]
        public virtual Supplier Supplier { get; set; } = null!;

        [ForeignKey(nameof(CreatedBy))]
        public virtual ApplicationUser CreatedByUser { get; set; } = null!;

        public virtual ICollection<PurchaseOrderItem> Items { get; set; } = new List<PurchaseOrderItem>();
        public virtual ICollection<GoodsReceipt> GoodsReceipts { get; set; } = new List<GoodsReceipt>();
        public virtual ICollection<SupplierPayment> Payments { get; set; } = new List<SupplierPayment>();
        public virtual ICollection<SupplierInvoice> SupplierInvoices { get; set; } = new List<SupplierInvoice>();
    }
}
