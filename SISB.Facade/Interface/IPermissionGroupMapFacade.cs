using SISB.Entities;

namespace SISB.Facade.Interface
{
    public interface IPermissionGroupMapFacade
    {
        Task<List<PermissionGroupMap>> GetPermissionGroupMapsAsync();
        Task<PermissionGroupMap?> GetPermissionGroupMapByIdAsync(int id);
        Task AddPermissionGroupMapAsync(PermissionGroupMap map);
        Task<bool> UpdatePermissionGroupMapAsync(PermissionGroupMap map);
        Task<bool> DeletePermissionGroupMapAsync(int id);
        Task<List<PermissionGroupMap>> GetByGroupIdAsync(int permissionGroupId);
    }
}
