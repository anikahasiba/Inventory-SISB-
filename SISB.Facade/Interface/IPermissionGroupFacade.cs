using SISB.Entities;

namespace SISB.Facade.Interface
{
    public interface IPermissionGroupFacade
    {
        Task<List<PermissionGroup>> GetPermissionGroupsAsync();
        Task<PermissionGroup?> GetPermissionGroupByIdAsync(int id);
        Task AddPermissionGroupAsync(PermissionGroup permissionGroup);
        Task<bool> UpdatePermissionGroupAsync(PermissionGroup permissionGroup);
        Task<bool> DeletePermissionGroupAsync(int id);
    }
}
