using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SISB.Entities;

namespace SISB.Web.UI.ViewModels.Payments
{
    public class SupplierPaymentViewModel
    {
        [Range(1, int.MaxValue, ErrorMessage = "Select a supplier.")]
        public int SupplierId { get; set; }

        public int? PurchaseOrderId { get; set; }

        [Range(typeof(decimal), "0.01", "999999999", ErrorMessage = "Enter a payment greater than zero.")]
        public decimal Amount { get; set; }

        [Required]
        public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;

        [StringLength(100)]
        public string? ReferenceNumber { get; set; }

        public List<SelectListItem> Suppliers { get; set; } = new();
        public List<SelectListItem> PurchaseOrders { get; set; } = new();
    }
}