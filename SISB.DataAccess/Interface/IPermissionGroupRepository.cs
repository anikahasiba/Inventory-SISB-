using SISB.Entities;

namespace SISB.DataAccess.Interface
{
    public interface IPermissionGroupRepository
    {
        Task<List<PermissionGroup>> GetAllAsync();
        Task<PermissionGroup?> GetByIdAsync(int id);
        Task AddAsync(PermissionGroup permissionGroup);
        Task<bool> UpdateAsync(PermissionGroup permissionGroup);
        Task<bool> DeleteAsync(int id);
    }
}
