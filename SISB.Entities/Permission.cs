using System.ComponentModel.DataAnnotations;

namespace SISB.Entities
{
    public class Permission
    {
        [Key]
        public int Id { get; set; }

        public int? ParentId { get; set; }

        [StringLength(500)]
        public string? Name { get; set; }

        [StringLength(500)]
        public string? DisplayText { get; set; }

        public bool? IsActive { get; set; }
    }
}
