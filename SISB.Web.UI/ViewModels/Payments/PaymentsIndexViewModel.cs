using SISB.Entities;

namespace SISB.Web.UI.ViewModels.Payments
{
    public class PaymentsIndexViewModel
    {
        public List<CustomerPayment> CustomerPayments { get; set; } = new();
        public List<SupplierPayment> SupplierPayments { get; set; } = new();
        public decimal CustomerCollection { get; set; }
        public decimal SupplierDisbursement { get; set; }
    }
}