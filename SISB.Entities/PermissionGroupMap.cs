using System.ComponentModel.DataAnnotations;

namespace SISB.Entities
{
    public class PermissionGroupMap
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int PermissionGroupId { get; set; }

        [Required]
        public int PermissionId { get; set; }

        [Required]
        public bool IsActive { get; set; }
    }
}
