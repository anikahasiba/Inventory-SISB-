
using Microsoft.AspNetCore.Identity;
using SISB.Entities;

namespace SISB.DataAccess.Interface
{
    public interface IUserManagementRepository
    {
        Task<List<ApplicationUser>> GetAllAsync();

        Task<ApplicationUser?> GetByIdAsync(string id);

        Task<IList<string>> GetRolesAsync(ApplicationUser user);

        Task<bool> IsLockedOutAsync(ApplicationUser user);

        Task<DateTimeOffset?> GetLockoutEndDateAsync(
            ApplicationUser user);

        Task<IdentityResult> CreateAsync(
            ApplicationUser user,
            string password);

        Task<IdentityResult> DeleteAsync(ApplicationUser user);

        Task<IdentityResult> UpdateAsync(ApplicationUser user);

        Task<IdentityResult> ReplaceRoleAsync(
            ApplicationUser user,
            string role);

        Task<IdentityResult> SetLockoutEndDateAsync(
            ApplicationUser user,
            DateTimeOffset? endDate);

        Task<IdentityResult> ResetAccessFailedCountAsync(
            ApplicationUser user);

        Task<bool> HasAnotherActiveOwnerAsync(string exceptUserId);
    }
}
