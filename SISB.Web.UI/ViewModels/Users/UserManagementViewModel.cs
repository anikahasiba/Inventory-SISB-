using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.ViewModels.Users
{
    public class UserManagementIndexViewModel
    {
        public List<UserListItemViewModel> Users { get; set; } = new();
        public List<string> Roles { get; set; } = new();
        public string? Search { get; set; }
        public string? RoleFilter { get; set; }
        public string? StatusFilter { get; set; }
        public int ActiveUsers { get; set; }
        public int LockedUsers { get; set; }
        public int InactiveUsers { get; set; }
    }

    public class UserListItemViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public bool IsLockedOut { get; set; }
        public bool IsCurrentUser { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class CreateUserViewModel
    {
        [Required, StringLength(100)]
        [Display(Name = "Full name")]
        public string FullName { get; set; } = string.Empty;

        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required, MinLength(8)]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required]
        public string Role { get; set; } = "Sales Staff";

        public List<string> Roles { get; set; } = new();
    }
}