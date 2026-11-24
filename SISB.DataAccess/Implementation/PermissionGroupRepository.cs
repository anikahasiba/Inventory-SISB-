using Microsoft.EntityFrameworkCore;
using SISB.Entities;
using SISB.DataAccess.Interface;

namespace SISB.DataAccess.Implementation
{
    public class PermissionGroupRepository : IPermissionGroupRepository
    {
        private readonly ApplicationDbContext _context;
        public PermissionGroupRepository(ApplicationDbContext context) => _context = context;

        public Task<List<PermissionGroup>> GetAllAsync() => _context.PermissionGroups.AsNoTracking().ToListAsync();
        public Task<PermissionGroup?> GetByIdAsync(int id) => _context.PermissionGroups.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        public async Task AddAsync(PermissionGroup permissionGroup) { await _context.PermissionGroups.AddAsync(permissionGroup); await _context.SaveChangesAsync(); }
        public async Task<bool> UpdateAsync(PermissionGroup permissionGroup) { var entity = await _context.PermissionGroups.FindAsync(permissionGroup.Id); if (entity == null) return false; _context.Entry(entity).CurrentValues.SetValues(permissionGroup); await _context.SaveChangesAsync(); return true; }
        public async Task<bool> DeleteAsync(int id) { var entity = await _context.PermissionGroups.FindAsync(id); if (entity == null) return false; _context.PermissionGroups.Remove(entity); await _context.SaveChangesAsync(); return true; }
    }
}
