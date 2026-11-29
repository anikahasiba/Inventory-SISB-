using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SISB.Entities;

namespace SISB.Web.UI.ViewModels.Payments
{
    public class CustomerPaymentViewModel
    {
        [Range(1, int.MaxValue, ErrorMessage = "Select a customer.")]
        public int CustomerId { get; set; }

        [Required(ErrorMessage = "Select the invoice receiving this payment.")]
        [Range(1, int.MaxValue)]
        public int? SaleId { get; set; }

        [Range(typeof(decimal), "0.01", "999999999", ErrorMessage = "Enter a payment greater than zero.")]
        public decimal Amount { get; set; }

        [Required]
        public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;

        [StringLength(100)]
        public string? ReferenceNumber { get; set; }

        public List<SelectListItem> Customers { get; set; } = new();
        public List<SelectListItem> Invoices { get; set; } = new();
    }
}