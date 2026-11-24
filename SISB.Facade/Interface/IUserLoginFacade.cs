using SISB.Entities;

namespace SISB.Facade.Interface
{
    public interface IUserLoginFacade
    {
        Task<List<UserLogin>> GetUserLoginsAsync();
        Task<UserLogin?> GetUserLoginByIdAsync(int id);
        Task AddUserLoginAsync(UserLogin userLogin);
        Task<bool> UpdateUserLoginAsync(UserLogin userLogin);
        Task<bool> DeleteUserLoginAsync(int id);
        Task<UserLogin?> GetByUserIdAsync(Guid userId);
        Task<UserLogin?> GetByUserNameAsync(string userName);
    }
}
