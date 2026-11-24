using Microsoft.EntityFrameworkCore;
using SISB.Entities;
using SISB.DataAccess.Interface;

namespace SISB.DataAccess.Implementation
{
    public class PermissionRepository : IPermissionRepository
    {
        private readonly ApplicationDbContext _context;
        public PermissionRepository(ApplicationDbContext context) => _context = context;

        public Task<List<Permission>> GetAllAsync() => _context.Permissions.AsNoTracking().ToListAsync();
        public Task<Permission?> GetByIdAsync(int id) => _context.Permissions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        public async Task AddAsync(Permission permission) { await _context.Permissions.AddAsync(permission); await _context.SaveChangesAsync(); }
        public async Task<bool> UpdateAsync(Permission permission) { var entity = await _context.Permissions.FindAsync(permission.Id); if (entity == null) return false; _context.Entry(entity).CurrentValues.SetValues(permission); await _context.SaveChangesAsync(); return true; }
        public async Task<bool> DeleteAsync(int id) { var entity = await _context.Permissions.FindAsync(id); if (entity == null) return false; _context.Permissions.Remove(entity); await _context.SaveChangesAsync(); return true; }
    }
}
