using System.ComponentModel.DataAnnotations;
using SISB.Entities;
using SISB.Framework.Time;
using SISB.Web.UI.Validation;

namespace SISB.Web.UI.ViewModels.Payments;

public sealed class CustomerPaymentCreateViewModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select an outstanding invoice.")]
    public int SaleId { get; set; }

    [Range(typeof(decimal), "0.01", "999999999", ErrorMessage = "Payment amount must be greater than zero.")]
    public decimal Amount { get; set; }

    [Required(ErrorMessage = "Select a payment method.")]
    public PaymentMethod? PaymentMethod { get; set; } = SISB.Entities.PaymentMethod.Cash;

    [DateOnlyNotDefault(ErrorMessage = "Payment date is required.")]
    [NotAfterBangladeshToday(ErrorMessage = "Payment date cannot be in the future.")]
    public DateOnly PaymentDate { get; set; } = DateOnly.FromDateTime(BangladeshTime.Today);

    [StringLength(100)]
    public string? ReferenceNumber { get; set; }
}

public sealed class SupplierPaymentCreateViewModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Select a purchase order with received goods.")]
    public int PurchaseOrderId { get; set; }

    [Range(typeof(decimal), "0.01", "999999999", ErrorMessage = "Payment amount must be greater than zero.")]
    public decimal Amount { get; set; }

    [Required(ErrorMessage = "Select a payment method.")]
    public PaymentMethod? PaymentMethod { get; set; } = SISB.Entities.PaymentMethod.Cash;

    [DateOnlyNotDefault(ErrorMessage = "Payment date is required.")]
    [NotAfterBangladeshToday(ErrorMessage = "Payment date cannot be in the future.")]
    public DateOnly PaymentDate { get; set; } = DateOnly.FromDateTime(BangladeshTime.Today);

    [StringLength(100)]
    public string? ReferenceNumber { get; set; }
}
