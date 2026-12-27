using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.ViewModels.Account
{
    public class RegisterViewModel
    {
        [Required]
        [StringLength(100)]
        [Display(Name = "Full Name")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Email address is required.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(254, ErrorMessage = "Email address cannot exceed 254 characters.")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Phone number is required.")]
        [StringLength(20)]
        [RegularExpression("^(?:(?:\\+|00)?880[\\s().-]*1[3-9](?:[\\s().-]*\\d){8}|01[3-9](?:[\\s().-]*\\d){8}|(?:\\+|00)[1-9](?:[\\s().-]*\\d){6,14})$", ErrorMessage = "Enter a valid Bangladesh or international phone number.")]
        [Display(Name = "Phone Number")]
        public string PhoneNumber { get; set; } = string.Empty;

        [Required]
        [StringLength(100, MinimumLength = 6)]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Password)]
        [Compare("Password", ErrorMessage = "Passwords do not match.")]
        [Display(Name = "Confirm Password")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}