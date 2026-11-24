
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

        [Range(0, 100000000)]
        public decimal Discount { get; set; }

        [Range(0, 100000000)]
        public decimal PaidAmount { get; set; }

        public List<SaleLineViewModel> Items { get; set; } = new();
    }

    public class SaleLineViewModel
    {
        public int ProductId { get; set; }

        [Range(1, int.MaxValue)]
        public decimal Quantity { get; set; }

        [Range(0.01, 100000000)]
        public decimal UnitPrice { get; set; }
    }
}
