using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class AiChatLogRepository : IAiChatLogRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public AiChatLogRepository(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<List<AiChatLog>> GetAllAsync()
        {
            return await _dbContext.AiChatLogs
                .AsNoTracking()
                .OrderByDescending(x => x.AiChatLogId)
                .ToListAsync();
        }

        public async Task<List<AiChatLog>> GetRecentForUserAsync(string userId, int take)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return new List<AiChatLog>();

            var limit = Math.Clamp(take, 1, 25);
            return await _dbContext.AiChatLogs
                .AsNoTracking()
                .Where(x => x.UserId == userId)
                .OrderByDescending(x => x.CreatedAt)
                .Take(limit)
                .ToListAsync();
        }

        public async Task<AiChatLog?> GetByIdAsync(int id)
        {
            return await _dbContext.AiChatLogs.FindAsync(id);
        }

        public async Task AddAsync(AiChatLog aiChatLog)
        {
            await _dbContext.AiChatLogs.AddAsync(aiChatLog);
            await _dbContext.SaveChangesAsync();
        }

        public async Task UpdateAsync(AiChatLog aiChatLog)
        {
            _dbContext.AiChatLogs.Update(aiChatLog);
            await _dbContext.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var aiChatLog = await _dbContext.AiChatLogs.FindAsync(id);

            if (aiChatLog == null)
                return;

            _dbContext.AiChatLogs.Remove(aiChatLog);
            await _dbContext.SaveChangesAsync();
        }
    }
}
