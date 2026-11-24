using SISB.Entities;

namespace SISB.DataAccess.Interface
{
    public interface IUserPermissionRepository
    {
        Task<List<UserPermission>> GetAllAsync();
        Task<UserPermission?> GetByIdAsync(int id);
        Task<List<UserPermission>> GetByPermissionIdAsync(int permissionId);
        Task<List<UserPermission>> GetByPermissionGroupIdAsync(int permissionGroupId);
        Task AddAsync(UserPermission userPermission);
        Task<bool> UpdateAsync(UserPermission userPermission);
        Task<bool> DeleteAsync(int id);
    }
}
