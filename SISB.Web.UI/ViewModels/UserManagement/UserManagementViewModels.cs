using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.ViewModels.UserManagement;

public sealed class UserIndexViewModel
{
    public List<UserListItemViewModel> Users { get; set; } = new();
    public string? Search { get; set; }
    public string? Role { get; set; }
    public string? Status { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalPages { get; set; }
    public int TotalUsers { get; set; }
    public int ActiveUsers { get; set; }
    public int InactiveUsers { get; set; }
    public int LockedUsers { get; set; }
}

public sealed class UserListItemViewModel
{
    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = "Unassigned";
    public bool IsActive { get; set; }
    public bool IsLockedOut { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class CreateUserViewModel
{
    [Required, StringLength(100)]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Phone number is required."), StringLength(20)]
    [RegularExpression("^(?:(?:\\+|00)?880[\\s().-]*1[3-9](?:[\\s().-]*\\d){8}|01[3-9](?:[\\s().-]*\\d){8}|(?:\\+|00)[1-9](?:[\\s().-]*\\d){6,14})$", ErrorMessage = "Enter a valid Bangladesh or international phone number.")]
    [Display(Name = "Phone number")]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required]
    public string Role { get; set; } = "Sales Staff";

    [Required, DataType(DataType.Password), StringLength(128, MinimumLength = 12)]
    public string Password { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Compare(nameof(Password))]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class EditUserViewModel
{
    [Required]
    public string Id { get; set; } = string.Empty;

    [Required, StringLength(100)]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Phone number is required."), StringLength(20)]
    [RegularExpression("^(?:(?:\\+|00)?880[\\s().-]*1[3-9](?:[\\s().-]*\\d){8}|01[3-9](?:[\\s().-]*\\d){8}|(?:\\+|00)[1-9](?:[\\s().-]*\\d){6,14})$", ErrorMessage = "Enter a valid Bangladesh or international phone number.")]
    [Display(Name = "Phone number")]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required]
    public string Role { get; set; } = string.Empty;
}

public sealed class ResetUserPasswordViewModel
{
    [Required]
    public string Id { get; set; } = string.Empty;

    [EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), StringLength(128, MinimumLength = 12)]
    public string Password { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Compare(nameof(Password))]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
