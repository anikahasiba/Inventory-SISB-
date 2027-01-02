using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SISB.Entities
{
    public class SupplierInvoice
    {
        [Key]
        public int SupplierInvoiceId { get; set; }

        public int SupplierId { get; set; }
        public int PurchaseOrderId { get; set; }

        [Required, StringLength(100)]
        public string InvoiceNumber { get; set; } = string.Empty;

        public DateOnly InvoiceDate { get; set; }

        [Column(TypeName = "decimal(18, 2)")]
        [Range(typeof(decimal), "0.01", "999999999")]
        public decimal Amount { get; set; }

        [StringLength(500)]
        public string? DocumentPath { get; set; }

        [StringLength(1000)]
        public string? Notes { get; set; }

        [Required, StringLength(30)]
        public string Status { get; set; } = "Submitted";

        public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
        public string? ReviewedBy { get; set; }
        public DateTime? ReviewedAt { get; set; }

        [StringLength(500)]
        public string? RejectionReason { get; set; }

        [ForeignKey(nameof(SupplierId))]
        public virtual Supplier Supplier { get; set; } = null!;

        [ForeignKey(nameof(PurchaseOrderId))]
        public virtual PurchaseOrder PurchaseOrder { get; set; } = null!;

        [ForeignKey(nameof(ReviewedBy))]
        public virtual ApplicationUser? ReviewedByUser { get; set; }
    }
}
