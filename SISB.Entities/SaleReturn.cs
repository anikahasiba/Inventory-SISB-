using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SISB.Entities
{
    public enum SaleReturnStatus
    {
        Pending = 0,
        Approved = 1,
        Rejected = 2
    }

    public class SaleReturn
    {
        [Key]
        public int SaleReturnId { get; set; }

        [Required, StringLength(50)]
        public string ReturnNo { get; set; } = string.Empty;

        public int SaleId { get; set; }

        [Required]
        public string RequestedBy { get; set; } = string.Empty;

        public DateTime RequestedAt { get; set; } = DateTime.UtcNow;

        // Set only after a Manager approves or rejects the request.
        public string? ProcessedBy { get; set; }
        public DateTime? ProcessedAt { get; set; }

        // Retained for compatibility with existing return history and list ordering.
        public DateTime ReturnDate { get; set; } = DateTime.UtcNow;

        [Required, StringLength(500, MinimumLength = 10)]
        public string Reason { get; set; } = string.Empty;

        [StringLength(500)]
        public string? RejectionReason { get; set; }

        public SaleReturnStatus Status { get; set; } = SaleReturnStatus.Pending;

        [Column(TypeName = "decimal(18, 2)")]
        public decimal TotalAmount { get; set; }

        [ForeignKey(nameof(SaleId))]
        public virtual Sale Sale { get; set; } = null!;

        [ForeignKey(nameof(RequestedBy))]
        public virtual ApplicationUser RequestedByUser { get; set; } = null!;

        [ForeignKey(nameof(ProcessedBy))]
        public virtual ApplicationUser? ProcessedByUser { get; set; }

        public virtual ICollection<SaleReturnItem> Items { get; set; } = new List<SaleReturnItem>();
    }
}
