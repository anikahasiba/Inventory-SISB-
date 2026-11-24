using Microsoft.EntityFrameworkCore;
using SISB.Entities;
using SISB.DataAccess.Interface;

namespace SISB.DataAccess.Implementation
{
    public class UserPermissionRepository : IUserPermissionRepository
    {
        private readonly ApplicationDbContext _context;
        public UserPermissionRepository(ApplicationDbContext context) => _context = context;

        public Task<List<UserPermission>> GetAllAsync() => _context.UserPermissions.AsNoTracking().ToListAsync();
        public Task<UserPermission?> GetByIdAsync(int id) => _context.UserPermissions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        public Task<List<UserPermission>> GetByPermissionIdAsync(int permissionId) => _context.UserPermissions.AsNoTracking().Where(x => x.PermissionId == permissionId).ToListAsync();
        public Task<List<UserPermission>> GetByPermissionGroupIdAsync(int permissionGroupId) => _context.UserPermissions.AsNoTracking().Where(x => x.PermissionGroupId == permissionGroupId).ToListAsync();
        public async Task AddAsync(UserPermission userPermission) { await _context.UserPermissions.AddAsync(userPermission); await _context.SaveChangesAsync(); }
        public async Task<bool> UpdateAsync(UserPermission userPermission) { var entity = await _context.UserPermissions.FindAsync(userPermission.Id); if (entity == null) return false; _context.Entry(entity).CurrentValues.SetValues(userPermission); await _context.SaveChangesAsync(); return true; }
        public async Task<bool> DeleteAsync(int id) { var entity = await _context.UserPermissions.FindAsync(id); if (entity == null) return false; _context.UserPermissions.Remove(entity); await _context.SaveChangesAsync(); return true; }
    }
}
