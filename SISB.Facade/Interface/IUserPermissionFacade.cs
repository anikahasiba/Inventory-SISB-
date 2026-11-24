using SISB.Entities;

namespace SISB.Facade.Interface
{
    public interface IUserPermissionFacade
    {
        Task<List<UserPermission>> GetUserPermissionsAsync();
        Task<UserPermission?> GetUserPermissionByIdAsync(int id);
        Task AddUserPermissionAsync(UserPermission userPermission);
        Task<bool> UpdateUserPermissionAsync(UserPermission userPermission);
        Task<bool> DeleteUserPermissionAsync(int id);
        Task<List<UserPermission>> GetByPermissionIdAsync(int permissionId);
        Task<List<UserPermission>> GetByPermissionGroupIdAsync(int permissionGroupId);
    }
}
