using Microsoft.EntityFrameworkCore;
using SISB.Entities;
using SISB.DataAccess.Interface;

namespace SISB.DataAccess.Implementation
{
    public class PermissionGroupMapRepository : IPermissionGroupMapRepository
    {
        private readonly ApplicationDbContext _context;
        public PermissionGroupMapRepository(ApplicationDbContext context) => _context = context;

        public Task<List<PermissionGroupMap>> GetAllAsync() => _context.PermissionGroupMaps.AsNoTracking().ToListAsync();
        public Task<PermissionGroupMap?> GetByIdAsync(int id) => _context.PermissionGroupMaps.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        public Task<List<PermissionGroupMap>> GetByGroupIdAsync(int permissionGroupId) => _context.PermissionGroupMaps.AsNoTracking().Where(x => x.PermissionGroupId == permissionGroupId).ToListAsync();
        public async Task AddAsync(PermissionGroupMap map) { await _context.PermissionGroupMaps.AddAsync(map); await _context.SaveChangesAsync(); }
        public async Task<bool> UpdateAsync(PermissionGroupMap map) { var entity = await _context.PermissionGroupMaps.FindAsync(map.Id); if (entity == null) return false; _context.Entry(entity).CurrentValues.SetValues(map); await _context.SaveChangesAsync(); return true; }
        public async Task<bool> DeleteAsync(int id) { var entity = await _context.PermissionGroupMaps.FindAsync(id); if (entity == null) return false; _context.PermissionGroupMaps.Remove(entity); await _context.SaveChangesAsync(); return true; }
    }
}
