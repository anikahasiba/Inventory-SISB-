
using Microsoft.AspNetCore.Identity;
using SISB.Entities;

namespace SISB.Facade.Interface
{
    public interface IUserManagementFacade
    {
        Task<List<ApplicationUser>> GetAllAsync();

        Task<ApplicationUser?> GetByIdAsync(string id);

        Task<IList<string>> GetRolesAsync(ApplicationUser user);

        Task<bool> IsLockedOutAsync(ApplicationUser user);

        Task<DateTimeOffset?> GetLockoutEndDateAsync(
            ApplicationUser user);

        Task<IdentityResult> CreateAsync(
            ApplicationUser user,
            string password,
            string role);

        Task<IdentityResult> UpdateAsync(
            string id,
            string fullName,
            string email,
            string role,
            bool isActive,
            string? currentUserId);

        Task<IdentityResult> SetActiveAsync(
            string id,
            bool active,
            string? currentUserId);

        Task<IdentityResult> UnlockAsync(string id);
    }
}
