using SISB.Entities;

namespace SISB.DataAccess.Interface
{
    public interface IPermissionGroupMapRepository
    {
        Task<List<PermissionGroupMap>> GetAllAsync();
        Task<PermissionGroupMap?> GetByIdAsync(int id);
        Task<List<PermissionGroupMap>> GetByGroupIdAsync(int permissionGroupId);
        Task AddAsync(PermissionGroupMap map);
        Task<bool> UpdateAsync(PermissionGroupMap map);
        Task<bool> DeleteAsync(int id);
    }
}
