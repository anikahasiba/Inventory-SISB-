
using System.ComponentModel.DataAnnotations;
using SISB.Entities;

namespace SISB.Web.UI.ViewModels
{
    public class SaleViewModel
    {
        public int SaleId { get; set; }

        public int? CustomerId { get; set; }

        [Required]
        public PaymentMethod PaymentMethod { get; set; }

        [Display(Name = "Deposit payment method")]
        public PaymentMethod InitialPaymentMethod { get; set; } = SISB.Entities.PaymentMethod.Cash;

        [StringLength(100)]
        public string? InitialPaymentReferenceNumber { get; set; }

        // Percentage entered by the user (0-100). The Sale entity stores the calculated money amount.
        [Range(typeof(decimal), "0", "100", ErrorMessage = "Discount percentage must be between 0 and 100.")]
        public decimal DiscountPercentage { get; set; }

        [Range(0, 100000000)]
        public decimal PaidAmount { get; set; }

        public List<SaleLineViewModel> Items { get; set; } = new();
    }

    public class SaleLineViewModel
    {
        public int ProductId { get; set; }

        [Range(typeof(decimal), "1", "2147483647", ErrorMessage = "Sale quantity must be a positive whole number.")]
        public decimal Quantity { get; set; }

        [Range(0.01, 100000000)]
        public decimal UnitPrice { get; set; }
    }
}
