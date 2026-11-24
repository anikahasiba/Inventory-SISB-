using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class UserPermissionFacade : IUserPermissionFacade
    {
        private readonly IUserPermissionRepository _repository;

        public UserPermissionFacade(IUserPermissionRepository repository)
        {
            _repository = repository;
        }

        public async Task<List<UserPermission>> GetUserPermissionsAsync()
        {
            return await _repository.GetAllAsync();
        }

        public async Task<UserPermission?> GetUserPermissionByIdAsync(int id)
        {
            return await _repository.GetByIdAsync(id);
        }

        public async Task AddUserPermissionAsync(UserPermission userPermission)
        {
            ArgumentNullException.ThrowIfNull(userPermission);
            await _repository.AddAsync(userPermission);
        }

        public async Task<bool> UpdateUserPermissionAsync(UserPermission userPermission)
        {
            ArgumentNullException.ThrowIfNull(userPermission);
            var existing = await _repository.GetByIdAsync(userPermission.Id);
            if (existing == null) return false;
            await _repository.UpdateAsync(userPermission);
            return true;
        }

        public async Task<bool> DeleteUserPermissionAsync(int id)
        {
            var existing = await _repository.GetByIdAsync(id);
            if (existing == null) return false;
            await _repository.DeleteAsync(id);
            return true;
        }

        public async Task<List<UserPermission>> GetByPermissionIdAsync(int permissionId)
        {
            return await _repository.GetByPermissionIdAsync(permissionId);
        }

        public async Task<List<UserPermission>> GetByPermissionGroupIdAsync(int permissionGroupId)
        {
            return await _repository.GetByPermissionGroupIdAsync(permissionGroupId);
        }
    }
}
