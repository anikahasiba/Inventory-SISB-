using SISB.Entities;

namespace SISB.DataAccess.Interface
{
    public interface IUserLoginRepository
    {
        Task<List<UserLogin>> GetAllAsync();
        Task<UserLogin?> GetByIdAsync(int id);
        Task<UserLogin?> GetByUserIdAsync(Guid userId);
        Task<UserLogin?> GetByUserNameAsync(string userName);
        Task AddAsync(UserLogin userLogin);
        Task<bool> UpdateAsync(UserLogin userLogin);
        Task<bool> DeleteAsync(int id);
    }
}
