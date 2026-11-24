using System.ComponentModel.DataAnnotations;

namespace SISB.Entities
{
    public class PermissionGroup
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [StringLength(50)]
        public string Name { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Tag { get; set; }
    }
}
