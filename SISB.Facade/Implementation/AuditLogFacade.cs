using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class AuditLogFacade : IAuditLogFacade
    {
        private readonly IAuditLogRepository _auditLogRepository;

        public AuditLogFacade(IAuditLogRepository auditLogRepository) =>
            _auditLogRepository = auditLogRepository;

        public Task<List<AuditLog>> GetAuditLogsAsync() =>
            _auditLogRepository.GetAllAsync();

        public Task<AuditLog?> GetAuditLogByIdAsync(int id) =>
            id <= 0 ? Task.FromResult<AuditLog?>(null) : _auditLogRepository.GetByIdAsync(id);

        public async Task AddAuditLogAsync(AuditLog auditLog)
        {
            ArgumentNullException.ThrowIfNull(auditLog);
            if (string.IsNullOrWhiteSpace(auditLog.UserId) ||
                string.IsNullOrWhiteSpace(auditLog.Entity) ||
                string.IsNullOrWhiteSpace(auditLog.Action))
                throw new ArgumentException("Audit log user, entity and action are required.");

            await _auditLogRepository.AddAsync(auditLog);
        }

        // Audit data must remain append-only.
        public Task<bool> UpdateAuditLogAsync(AuditLog auditLog) =>
            Task.FromResult(false);

        public Task<bool> DeleteAuditLogAsync(int id) =>
            Task.FromResult(false);
    }
}
