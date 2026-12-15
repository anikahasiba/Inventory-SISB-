using SISB.Entities;

namespace SISB.DataAccess.Interface
{
    public interface IAiChatLogRepository
    {
        Task<List<AiChatLog>> GetAllAsync();
        Task<List<AiChatLog>> GetRecentForUserAsync(string userId, int take);
        Task<AiChatLog?> GetByIdAsync(int id);
        Task AddAsync(AiChatLog aiChatLog);
        Task UpdateAsync(AiChatLog aiChatLog);
        Task DeleteAsync(int id);
    }
}
