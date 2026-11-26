
using Microsoft.AspNetCore.Mvc.Rendering;
using SISB.Entities;
using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.ViewModels.Reorder
{
    public class ReorderIndexViewModel
    {
        public List<ReorderSuggestion> Suggestions { get; set; } = new();

        public string? Search { get; set; }
        public string? StatusFilter { get; set; }

        public int TotalSuggestions { get; set; }
        public int OpenSuggestions { get; set; }
        public int ConvertedSuggestions { get; set; }
        public int DismissedSuggestions { get; set; }
    }

    public class ReorderSuggestionFormViewModel
    {
        public int ReorderSuggestionId { get; set; }

        [Required(ErrorMessage = "Please select a product.")]
        [Display(Name = "Product")]
        public int ProductId { get; set; }

        [Display(Name = "Supplier")]
        public int? SupplierId { get; set; }

        [Required]
        [Range(0.001, 999999999)]
        [Display(Name = "Suggested Quantity")]
        public decimal SuggestedQty { get; set; }

        [Required]
        [Range(0, 999999999)]
        [Display(Name = "Reorder Point")]
        public decimal ROP { get; set; }

        [Required]
        [Range(0, 999999)]
        [Display(Name = "Days of Stock Left")]
        public decimal DaysOfStockLeft { get; set; }

        [Required]
        public ReorderSuggestionStatus Status { get; set; }
            = ReorderSuggestionStatus.Open;

        public List<SelectListItem> Products { get; set; } = new();
        public List<SelectListItem> Suppliers { get; set; } = new();
    }
}
