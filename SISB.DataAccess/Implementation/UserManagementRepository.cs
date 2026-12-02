using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public sealed class UserManagementRepository : IUserManagementRepository
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ApplicationDbContext _db;

        public UserManagementRepository(
            UserManager<ApplicationUser> userManager,
            ApplicationDbContext db)
        {
            _userManager = userManager;
            _db = db;
        }

        public Task<List<ApplicationUser>> GetAllAsync() =>
            _userManager.Users.AsNoTracking().OrderBy(u => u.FullName).ToListAsync();

        public Task<ApplicationUser?> GetByIdAsync(string id) =>
            _userManager.FindByIdAsync(id);

        public Task<IList<string>> GetRolesAsync(ApplicationUser user) =>
            _userManager.GetRolesAsync(user);

        public Task<bool> IsLockedOutAsync(ApplicationUser user) =>
            _userManager.IsLockedOutAsync(user);

        public Task<DateTimeOffset?> GetLockoutEndDateAsync(ApplicationUser user) =>
            _userManager.GetLockoutEndDateAsync(user);

        public Task<IdentityResult> CreateAsync(ApplicationUser user, string password) =>
            _userManager.CreateAsync(user, password);

        public Task<IdentityResult> DeleteAsync(ApplicationUser user) =>
            _userManager.DeleteAsync(user);

        public Task<IdentityResult> UpdateAsync(ApplicationUser user) =>
            _userManager.UpdateAsync(user);

        public async Task<IdentityResult> ReplaceRoleAsync(ApplicationUser user, string role)
        {
            var existingRoles = await _userManager.GetRolesAsync(user);
            if (existingRoles.Count > 0)
            {
                var remove = await _userManager.RemoveFromRolesAsync(user, existingRoles);
                if (!remove.Succeeded) return remove;
            }

            var add = await _userManager.AddToRoleAsync(user, role);
            if (!add.Succeeded && existingRoles.Count > 0)
            {
                // Restore the previous role if the replacement fails; never leave an account unassigned.
                await _userManager.AddToRolesAsync(user, existingRoles);
            }

            return add;
        }

        public Task<IdentityResult> SetLockoutEndDateAsync(
            ApplicationUser user, DateTimeOffset? endDate) =>
            _userManager.SetLockoutEndDateAsync(user, endDate);

        public Task<IdentityResult> ResetAccessFailedCountAsync(ApplicationUser user) =>
            _userManager.ResetAccessFailedCountAsync(user);

        public async Task<bool> HasAnotherActiveOwnerAsync(string exceptUserId)
        {
            var ownerRoleId = await _db.Roles
                .Where(r => r.NormalizedName == "OWNER")
                .Select(r => r.Id)
                .SingleOrDefaultAsync();

            if (ownerRoleId == null) return false;

            return await _db.UserRoles
                .Where(ur => ur.RoleId == ownerRoleId && ur.UserId != exceptUserId)
                .Join(_db.Users.Where(u => u.IsActive),
                    ur => ur.UserId, u => u.Id, (ur, u) => u.Id)
                .AnyAsync();
        }
    }
}
