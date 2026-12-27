using System;
using System.ComponentModel.DataAnnotations;

namespace SISB.Entities
{
    public class UserLogin
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public Guid UserId { get; set; }

        [Required]
        [StringLength(250)]
        public string UserName { get; set; } = string.Empty;

        [Required]
        [StringLength(100)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(500)]
        public string EmailAddress { get; set; } = string.Empty;

        [Required]
        public bool IsActive { get; set; }

        [Required]
        public bool IsDeleted { get; set; }

        [Required]
        public Guid LastUpdatedBy { get; set; }

        [Required]
        public DateTime LastUpdatedDate { get; set; }
    }
}
