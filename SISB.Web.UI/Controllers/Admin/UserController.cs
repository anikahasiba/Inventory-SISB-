using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.Entities;
using SISB.Web.UI.ViewModels;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner")]
    public class UserController : Controller
    {
        private static readonly string[] ManagedRoles =
            { "Owner", "Manager", "Sales Staff", "Storekeeper" };

        private readonly UserManager<ApplicationUser> _userManager;

        public UserController(UserManager<ApplicationUser> userManager)
        {
            _userManager = userManager;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search, string? role, string? status)
        {
            var allUsers = await _userManager.Users
                .OrderBy(u => u.FullName)
                .ToListAsync();

            var rows = new List<UserManagementRowViewModel>();
            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            foreach (var user in allUsers)
            {
                var roles = await _userManager.GetRolesAsync(user);
                var lockoutEnd = await _userManager.GetLockoutEndDateAsync(user);
                var locked = lockoutEnd.HasValue &&
                             lockoutEnd.Value > DateTimeOffset.UtcNow;

                rows.Add(new UserManagementRowViewModel
                {
                    UserId = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? user.UserName ?? "",
                    Role = roles.FirstOrDefault() ?? "Unassigned",
                    IsActive = user.IsActive,
                    IsLocked = locked,
                    LockoutEnd = lockoutEnd?.UtcDateTime,
                    CreatedAt = user.CreatedAt,
                    IsCurrentUser = user.Id == currentUserId
                });
            }

            var model = new UserManagementViewModel
            {
                Search = search,
                RoleFilter = role,
                StatusFilter = status,
                TotalUsers = rows.Count,
                ActiveUsers = rows.Count(u => u.IsActive),
                InactiveUsers = rows.Count(u => !u.IsActive),
                LockedUsers = rows.Count(u => u.IsLocked),
            };

            IEnumerable<UserManagementRowViewModel> filtered = rows;
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                filtered = filtered.Where(u =>
                    u.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    u.Email.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(role) && ManagedRoles.Contains(role))
                filtered = filtered.Where(u => u.Role == role);

            if (status == "Active")
                filtered = filtered.Where(u => u.IsActive);
            else if (status == "Inactive")
                filtered = filtered.Where(u => !u.IsActive);
            else if (status == "Locked")
                filtered = filtered.Where(u => u.IsLocked);

            model.Users = filtered.ToList();
            ViewBag.Roles = ManagedRoles;
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeRole(string userId, string role)
        {
            if (string.IsNullOrWhiteSpace(userId) || !ManagedRoles.Contains(role))
                return BadRequest();

            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == currentUserId)
            {
                TempData["Error"] = "You cannot change your own role.";
                return RedirectToAction(nameof(Index));
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return NotFound();

            var currentRoles = await _userManager.GetRolesAsync(user);
            var currentlyOwner = currentRoles.Contains("Owner");
            if (currentlyOwner && role != "Owner" && user.IsActive &&
                await CountActiveOwnersAsync() <= 1)
            {
                TempData["Error"] = "At least one active Owner must remain.";
                return RedirectToAction(nameof(Index));
            }

            // Add the new role first so a failed assignment never leaves the account roleless.
            if (!currentRoles.Contains(role))
            {
                var added = await _userManager.AddToRoleAsync(user, role);
                if (!added.Succeeded)
                {
                    TempData["Error"] = string.Join("; ", added.Errors.Select(e => e.Description));
                    return RedirectToAction(nameof(Index));
                }
            }

            var rolesToRemove = currentRoles.Where(existing => existing != role).ToList();
            if (rolesToRemove.Count > 0)
            {
                var removed = await _userManager.RemoveFromRolesAsync(user, rolesToRemove);
                if (!removed.Succeeded)
                {
                    // Roll back the newly added role if the old assignment could not be removed.
                    if (!currentRoles.Contains(role))
                        await _userManager.RemoveFromRoleAsync(user, role);

                    TempData["Error"] = string.Join("; ", removed.Errors.Select(e => e.Description));
                    return RedirectToAction(nameof(Index));
                }
            }

            await _userManager.UpdateSecurityStampAsync(user);
            TempData["Success"] = $"Role updated for {user.FullName}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleActive(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return BadRequest();

            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == currentUserId)
            {
                TempData["Error"] = "You cannot deactivate your own account.";
                return RedirectToAction(nameof(Index));
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return NotFound();

            if (user.IsActive)
            {
                var roles = await _userManager.GetRolesAsync(user);
                if (roles.Contains("Owner") && await CountActiveOwnersAsync() <= 1)
                {
                    TempData["Error"] = "At least one active Owner must remain.";
                    return RedirectToAction(nameof(Index));
                }
            }

            user.IsActive = !user.IsActive;
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
                TempData["Error"] = string.Join("; ", result.Errors.Select(e => e.Description));
            else
            {
                await _userManager.UpdateSecurityStampAsync(user);
                TempData["Success"] = user.IsActive
                    ? $"{user.FullName} was activated."
                    : $"{user.FullName} was deactivated.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Unlock(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return NotFound();

            await _userManager.SetLockoutEndDateAsync(user, null);
            await _userManager.ResetAccessFailedCountAsync(user);
            TempData["Success"] = $"Sign-in lockout cleared for {user.FullName}.";
            return RedirectToAction(nameof(Index));
        }

        private async Task<int> CountActiveOwnersAsync()
        {
            var ownerIds = await _userManager.GetUsersInRoleAsync("Owner");
            return ownerIds.Count(u => u.IsActive);
        }
    }
}