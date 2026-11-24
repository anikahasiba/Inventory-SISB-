using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class UserLoginFacade : IUserLoginFacade
    {
        private readonly IUserLoginRepository _repository;

        public UserLoginFacade(IUserLoginRepository repository)
        {
            _repository = repository;
        }

        public async Task<List<UserLogin>> GetUserLoginsAsync()
        {
            return await _repository.GetAllAsync();
        }

        public async Task<UserLogin?> GetUserLoginByIdAsync(int id)
        {
            return await _repository.GetByIdAsync(id);
        }

        public async Task AddUserLoginAsync(UserLogin userLogin)
        {
            ArgumentNullException.ThrowIfNull(userLogin);
            await _repository.AddAsync(userLogin);
        }

        public async Task<bool> UpdateUserLoginAsync(UserLogin userLogin)
        {
            ArgumentNullException.ThrowIfNull(userLogin);
            var existing = await _repository.GetByIdAsync(userLogin.Id);
            if (existing == null) return false;
            await _repository.UpdateAsync(userLogin);
            return true;
        }

        public async Task<bool> DeleteUserLoginAsync(int id)
        {
            var existing = await _repository.GetByIdAsync(id);
            if (existing == null) return false;
            await _repository.DeleteAsync(id);
            return true;
        }

        public async Task<UserLogin?> GetByUserIdAsync(Guid userId)
        {
            return await _repository.GetByUserIdAsync(userId);
        }

        public async Task<UserLogin?> GetByUserNameAsync(string userName)
        {
            return await _repository.GetByUserNameAsync(userName);
        }
    }
}
