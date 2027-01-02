using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using SISB.Entities;
using SISB.Framework.Time;
using SISB.Web.UI.Validation;

namespace SISB.Web.UI.ViewModels.SupplierPortal
{
    public class SupplierDashboardViewModel
    {
        public Supplier Supplier { get; set; } = null!;
        public List<PurchaseOrder> RecentOrders { get; set; } = new();
        public int TotalOrders { get; set; }
        public int PendingConfirmations { get; set; }
        public int ConfirmedOrders { get; set; }
        public int DispatchedOrders { get; set; }
        public decimal TotalPayable { get; set; }
        public decimal TotalPaid { get; set; }
    }

    public class SupplierAccountCreateViewModel
    {
        [Range(1, int.MaxValue, ErrorMessage = "Select a supplier.")]
        [Display(Name = "Supplier")]
        public int SupplierId { get; set; }

        [Required, StringLength(100, MinimumLength = 12)]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required, DataType(DataType.Password)]
        [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
        [Display(Name = "Confirm password")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    public class SupplierChangePasswordViewModel
    {
        [Required, DataType(DataType.Password)]
        [Display(Name = "Current password")]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required, StringLength(128, MinimumLength = 12), DataType(DataType.Password)]
        [Display(Name = "New password")]
        public string NewPassword { get; set; } = string.Empty;

        [Required, DataType(DataType.Password), Compare(nameof(NewPassword))]
        [Display(Name = "Confirm new password")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    public class SupplierInvoiceCreateViewModel
    {
        [Range(1, int.MaxValue, ErrorMessage = "Select a purchase order.")]
        [Display(Name = "Purchase order")]
        public int PurchaseOrderId { get; set; }

        [Required, StringLength(100)]
        [Display(Name = "Invoice number")]
        public string InvoiceNumber { get; set; } = string.Empty;

        [DateOnlyNotDefault(ErrorMessage = "Invoice date is required.")]
        [NotAfterBangladeshToday(ErrorMessage = "Invoice date cannot be in the future.")]
        [Display(Name = "Invoice date")]
        public DateOnly InvoiceDate { get; set; } = DateOnly.FromDateTime(BangladeshTime.Today);

        [Range(typeof(decimal), "0.01", "999999999", ErrorMessage = "Invoice amount must be greater than zero.")]
        [Display(Name = "Invoice amount")]
        public decimal Amount { get; set; }

        [StringLength(1000)]
        public string? Notes { get; set; }

        [Required(ErrorMessage = "Attach the invoice document.")]
        [Display(Name = "Invoice document (PDF, JPG or PNG; max 5 MB)")]
        public IFormFile? InvoiceFile { get; set; }
    }
}
