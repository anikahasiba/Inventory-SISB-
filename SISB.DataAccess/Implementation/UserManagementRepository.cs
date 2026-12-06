
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public sealed class UserManagementRepository
        : IUserManagementRepository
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

        public Task<List<ApplicationUser>> GetAllAsync()
        {
            return _userManager.Users
                .AsNoTracking()
                .OrderBy(u => u.FullName)
                .ToListAsync();
        }

        public Task<ApplicationUser?> GetByIdAsync(string id)
        {
            return _userManager.FindByIdAsync(id);
        }

        public Task<IList<string>> GetRolesAsync(ApplicationUser user)
        {
            return _userManager.GetRolesAsync(user);
        }

        public Task<bool> IsLockedOutAsync(ApplicationUser user)
        {
            return _userManager.IsLockedOutAsync(user);
        }

        public Task<DateTimeOffset?> GetLockoutEndDateAsync(
            ApplicationUser user)
        {
            return _userManager.GetLockoutEndDateAsync(user);
        }

        public Task<IdentityResult> CreateAsync(
            ApplicationUser user,
            string password)
        {
            return _userManager.CreateAsync(user, password);
        }

        public Task<IdentityResult> DeleteAsync(ApplicationUser user)
        {
            return _userManager.DeleteAsync(user);
        }

        // Persists IsActive through Identity's configured user store.
        public Task<IdentityResult> UpdateAsync(ApplicationUser user)
        {
            return _userManager.UpdateAsync(user);
        }

        public async Task<IdentityResult> ReplaceRoleAsync(
            ApplicationUser user,
            string role)
        {
            var existingRoles =
                await _userManager.GetRolesAsync(user);

            if (existingRoles.Count > 0)
            {
                var remove = await _userManager.RemoveFromRolesAsync(
                    user,
                    existingRoles);

                if (!remove.Succeeded)
                    return remove;
            }

            var add = await _userManager.AddToRoleAsync(user, role);

            if (!add.Succeeded && existingRoles.Count > 0)
            {
                await _userManager.AddToRolesAsync(
                    user,
                    existingRoles);
            }

            return add;
        }

        public Task<IdentityResult> SetLockoutEndDateAsync(
            ApplicationUser user,
            DateTimeOffset? endDate)
        {
            return _userManager.SetLockoutEndDateAsync(
                user,
                endDate);
        }

        public Task<IdentityResult> ResetAccessFailedCountAsync(
            ApplicationUser user)
        {
            return _userManager.ResetAccessFailedCountAsync(user);
        }

        public async Task<bool> HasAnotherActiveOwnerAsync(
            string exceptUserId)
        {
            var ownerRoleId = await _db.Roles
                .Where(r => r.NormalizedName == "OWNER")
                .Select(r => r.Id)
                .SingleOrDefaultAsync();

            if (ownerRoleId == null)
                return false;

            return await _db.UserRoles
                .Where(ur =>
                    ur.RoleId == ownerRoleId &&
                    ur.UserId != exceptUserId)
                .Join(
                    _db.Users.Where(u => u.IsActive),
                    ur => ur.UserId,
                    user => user.Id,
                    (ur, user) => user.Id)
                .AnyAsync();
        }
    }
}
