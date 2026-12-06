
using Microsoft.AspNetCore.Identity;
using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public sealed class UserManagementFacade : IUserManagementFacade
    {
        private static readonly HashSet<string> AllowedRoles =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "Owner",
                "Manager",
                "Sales Staff"
            };

        private readonly IUserManagementRepository _users;

        public UserManagementFacade(
            IUserManagementRepository users)
        {
            _users = users;
        }

        public Task<List<ApplicationUser>> GetAllAsync()
            => _users.GetAllAsync();

        public Task<ApplicationUser?> GetByIdAsync(string id)
            => _users.GetByIdAsync(id);

        public Task<IList<string>> GetRolesAsync(ApplicationUser user)
            => _users.GetRolesAsync(user);

        public Task<bool> IsLockedOutAsync(ApplicationUser user)
            => _users.IsLockedOutAsync(user);

        public Task<DateTimeOffset?> GetLockoutEndDateAsync(
            ApplicationUser user)
            => _users.GetLockoutEndDateAsync(user);

        public async Task<IdentityResult> CreateAsync(
            ApplicationUser user,
            string password,
            string role)
        {
            if (!AllowedRoles.Contains(role))
                return Failed("The selected role is not supported.");

            var create = await _users.CreateAsync(user, password);

            if (!create.Succeeded)
                return create;

            var assign = await _users.ReplaceRoleAsync(user, role);

            if (!assign.Succeeded)
                await _users.DeleteAsync(user);

            return assign;
        }

        public async Task<IdentityResult> UpdateAsync(
            string id,
            string fullName,
            string email,
            string role,
            bool isActive,
            string? currentUserId)
        {
            if (!AllowedRoles.Contains(role))
                return Failed("The selected role is not supported.");

            var user = await _users.GetByIdAsync(id);

            if (user == null)
                return Failed("User not found.");

            if (id == currentUserId && !isActive)
                return Failed("You cannot deactivate your own account.");

            var emailOwner = (await _users.GetAllAsync())
                .FirstOrDefault(u =>
                    u.Email != null &&
                    u.Email.Equals(
                        email.Trim(),
                        StringComparison.OrdinalIgnoreCase) &&
                    u.Id != id);

            if (emailOwner != null)
                return Failed("Email is already in use.");

            var currentRoles = await _users.GetRolesAsync(user);

            var currentlyOwner = currentRoles.Any(r =>
                r.Equals("Owner", StringComparison.OrdinalIgnoreCase));

            var remainsOwner = role.Equals(
                "Owner",
                StringComparison.OrdinalIgnoreCase);

            if (currentlyOwner &&
                user.IsActive &&
                (!isActive || !remainsOwner) &&
                !await _users.HasAnotherActiveOwnerAsync(user.Id))
            {
                return Failed("At least one active Owner must remain.");
            }

            user.FullName = fullName.Trim();
            user.Email = email.Trim();
            user.UserName = email.Trim();
            user.IsActive = isActive;

            var update = await _users.UpdateAsync(user);

            if (!update.Succeeded)
                return update;

            return await _users.ReplaceRoleAsync(user, role);
        }

        // IMPORTANT: Both activation and deactivation are handled here.
        public async Task<IdentityResult> SetActiveAsync(
            string id,
            bool active,
            string? currentUserId)
        {
            if (string.IsNullOrWhiteSpace(id))
                return Failed("Invalid user ID.");

            var user = await _users.GetByIdAsync(id);

            if (user == null)
                return Failed("User not found.");

            if (!active && id == currentUserId)
                return Failed("You cannot deactivate your own account.");

            var roles = await _users.GetRolesAsync(user);

            bool isOwner = roles.Any(r =>
                r.Equals("Owner", StringComparison.OrdinalIgnoreCase));

            if (!active && isOwner)
            {
                bool anotherActiveOwner =
                    await _users.HasAnotherActiveOwnerAsync(user.Id);

                if (!anotherActiveOwner)
                {
                    return Failed(
                        "At least one active Owner must remain.");
                }
            }

            // Set the requested status.
            user.IsActive = active;

            // Persist through ASP.NET Core Identity.
            return await _users.UpdateAsync(user);
        }

        public async Task<IdentityResult> UnlockAsync(string id)
        {
            var user = await _users.GetByIdAsync(id);

            if (user == null)
                return Failed("User not found.");

            var clearLockout =
                await _users.SetLockoutEndDateAsync(user, null);

            if (!clearLockout.Succeeded)
                return clearLockout;

            return await _users.ResetAccessFailedCountAsync(user);
        }

        private static IdentityResult Failed(string message)
        {
            return IdentityResult.Failed(
                new IdentityError
                {
                    Description = message
                });
        }
    }
}
