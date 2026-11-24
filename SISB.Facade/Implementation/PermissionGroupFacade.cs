using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class PermissionGroupFacade : IPermissionGroupFacade
    {
        private readonly IPermissionGroupRepository _repository;

        public PermissionGroupFacade(IPermissionGroupRepository repository)
        {
            _repository = repository;
        }

        public async Task<List<PermissionGroup>> GetPermissionGroupsAsync()
        {
            return await _repository.GetAllAsync();
        }

        public async Task<PermissionGroup?> GetPermissionGroupByIdAsync(int id)
        {
            return await _repository.GetByIdAsync(id);
        }

        public async Task AddPermissionGroupAsync(PermissionGroup permissionGroup)
        {
            ArgumentNullException.ThrowIfNull(permissionGroup);
            await _repository.AddAsync(permissionGroup);
        }

        public async Task<bool> UpdatePermissionGroupAsync(PermissionGroup permissionGroup)
        {
            ArgumentNullException.ThrowIfNull(permissionGroup);
            var existing = await _repository.GetByIdAsync(permissionGroup.Id);
            if (existing == null) return false;
            await _repository.UpdateAsync(permissionGroup);
            return true;
        }

        public async Task<bool> DeletePermissionGroupAsync(int id)
        {
            var existing = await _repository.GetByIdAsync(id);
            if (existing == null) return false;
            await _repository.DeleteAsync(id);
            return true;
        }
    }
}
