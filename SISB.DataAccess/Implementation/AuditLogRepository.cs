using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class AuditLogRepository : IAuditLogRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public AuditLogRepository(ApplicationDbContext dbContext) =>
            _dbContext = dbContext;

        public async Task<List<AuditLog>> GetAllAsync() =>
            await _dbContext.AuditLogs
                .AsNoTracking()
                .Include(x => x.User)
                .OrderByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.AuditLogId)
                .ToListAsync();

        public Task<AuditLog?> GetByIdAsync(int id) =>
            _dbContext.AuditLogs
                .AsNoTracking()
                .Include(x => x.User)
                .FirstOrDefaultAsync(x => x.AuditLogId == id);

        public async Task AddAsync(AuditLog auditLog)
        {
            ArgumentNullException.ThrowIfNull(auditLog);
            await _dbContext.AuditLogs.AddAsync(auditLog);
            await _dbContext.SaveChangesAsync();
        }

        public Task UpdateAsync(AuditLog auditLog) =>
            throw new InvalidOperationException("Audit log entries are immutable.");

        public Task DeleteAsync(int id) =>
            throw new InvalidOperationException("Audit log entries cannot be deleted.");
    }
}
