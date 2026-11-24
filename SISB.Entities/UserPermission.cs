using System.ComponentModel.DataAnnotations;

namespace SISB.Entities
{
    public class UserPermission
    {
        [Key]
        public int Id { get; set; }

        public int? PermissionId { get; set; }

        public int? PermissionGroupId { get; set; }
    }
}
