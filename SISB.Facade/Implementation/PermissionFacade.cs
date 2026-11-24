using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class PermissionFacade : IPermissionFacade
    {
        private readonly IPermissionRepository _repository;

        public PermissionFacade(IPermissionRepository repository)
        {
            _repository = repository;
        }

        public async Task<List<Permission>> GetPermissionsAsync()
        {
            return await _repository.GetAllAsync();
        }

        public async Task<Permission?> GetPermissionByIdAsync(int id)
        {
            return await _repository.GetByIdAsync(id);
        }

        public async Task AddPermissionAsync(Permission permission)
        {
            ArgumentNullException.ThrowIfNull(permission);
            await _repository.AddAsync(permission);
        }

        public async Task<bool> UpdatePermissionAsync(Permission permission)
        {
            ArgumentNullException.ThrowIfNull(permission);
            var existing = await _repository.GetByIdAsync(permission.Id);
            if (existing == null) return false;
            await _repository.UpdateAsync(permission);
            return true;
        }

        public async Task<bool> DeletePermissionAsync(int id)
        {
            var existing = await _repository.GetByIdAsync(id);
            if (existing == null) return false;
            await _repository.DeleteAsync(id);
            return true;
        }
    }
}
