using Microsoft.EntityFrameworkCore;
using SISB.Entities;
using SISB.DataAccess.Interface;

namespace SISB.DataAccess.Implementation
{
    public class UserLoginRepository : IUserLoginRepository
    {
        private readonly ApplicationDbContext _context;
        public UserLoginRepository(ApplicationDbContext context) => _context = context;

        public Task<List<UserLogin>> GetAllAsync() => _context.UserLogins.AsNoTracking().ToListAsync();
        public Task<UserLogin?> GetByIdAsync(int id) => _context.UserLogins.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        public Task<UserLogin?> GetByUserIdAsync(Guid userId) => _context.UserLogins.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
        public Task<UserLogin?> GetByUserNameAsync(string userName) => _context.UserLogins.AsNoTracking().FirstOrDefaultAsync(x => x.UserName == userName);
        public async Task AddAsync(UserLogin userLogin) { await _context.UserLogins.AddAsync(userLogin); await _context.SaveChangesAsync(); }
        public async Task<bool> UpdateAsync(UserLogin userLogin) { var entity = await _context.UserLogins.FindAsync(userLogin.Id); if (entity == null) return false; _context.Entry(entity).CurrentValues.SetValues(userLogin); await _context.SaveChangesAsync(); return true; }
        public async Task<bool> DeleteAsync(int id) { var entity = await _context.UserLogins.FindAsync(id); if (entity == null) return false; _context.UserLogins.Remove(entity); await _context.SaveChangesAsync(); return true; }
    }
}
