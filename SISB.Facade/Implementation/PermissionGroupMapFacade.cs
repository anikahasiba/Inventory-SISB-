using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class PermissionGroupMapFacade : IPermissionGroupMapFacade
    {
        private readonly IPermissionGroupMapRepository _repository;

        public PermissionGroupMapFacade(IPermissionGroupMapRepository repository)
        {
            _repository = repository;
        }

        public async Task<List<PermissionGroupMap>> GetPermissionGroupMapsAsync()
        {
            return await _repository.GetAllAsync();
        }

        public async Task<PermissionGroupMap?> GetPermissionGroupMapByIdAsync(int id)
        {
            return await _repository.GetByIdAsync(id);
        }

        public async Task AddPermissionGroupMapAsync(PermissionGroupMap map)
        {
            ArgumentNullException.ThrowIfNull(map);
            await _repository.AddAsync(map);
        }

        public async Task<bool> UpdatePermissionGroupMapAsync(PermissionGroupMap map)
        {
            ArgumentNullException.ThrowIfNull(map);
            var existing = await _repository.GetByIdAsync(map.Id);
            if (existing == null) return false;
            await _repository.UpdateAsync(map);
            return true;
        }

        public async Task<bool> DeletePermissionGroupMapAsync(int id)
        {
            var existing = await _repository.GetByIdAsync(id);
            if (existing == null) return false;
            await _repository.DeleteAsync(id);
            return true;
        }

        public async Task<List<PermissionGroupMap>> GetByGroupIdAsync(int permissionGroupId)
        {
            return await _repository.GetByGroupIdAsync(permissionGroupId);
        }
    }
}
