using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.Entities;
using SISB.Web.UI.ViewModels.Users;
using System.Security.Claims;
using SISB.Facade.Interface;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner")]
    public class UserController : Controller
    {
        private static readonly string[] ManagedRoles = { "Owner", "Manager", "Sales Staff" };
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IAuditLogFacade _auditLogFacade;

        public UserController(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager, IAuditLogFacade auditLogFacade)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _auditLogFacade = auditLogFacade;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search, string? role, string? status)
        {
            var users = await _userManager.Users.AsNoTracking().OrderBy(u => u.FullName).ToListAsync();
            var rows = new List<UserListItemViewModel>();

            foreach (var user in users)
            {
                var roles = await _userManager.GetRolesAsync(user);
                rows.Add(new UserListItemViewModel
                {
                    Id = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? user.UserName ?? string.Empty,
                    Role = roles.FirstOrDefault() ?? "Unassigned",
                    IsActive = user.IsActive,
                    IsLockedOut = user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow,
                    CreatedAt = user.CreatedAt,
                    IsCurrentUser = user.Id == User.FindFirstValue(ClaimTypes.NameIdentifier)
                });
            }

            var activeCount = rows.Count(x => x.IsActive);
            var lockedCount = rows.Count(x => x.IsActive && x.IsLockedOut);
            var inactiveCount = rows.Count(x => !x.IsActive);

            IEnumerable<UserListItemViewModel> filtered = rows;
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                filtered = filtered.Where(x =>
                    x.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Email.Contains(term, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(role))
                filtered = filtered.Where(x => x.Role.Equals(role, StringComparison.OrdinalIgnoreCase));
            if (status == "Active") filtered = filtered.Where(x => x.IsActive && !x.IsLockedOut);
            else if (status == "Locked") filtered = filtered.Where(x => x.IsActive && x.IsLockedOut);
            else if (status == "Inactive") filtered = filtered.Where(x => !x.IsActive);

            var model = new UserManagementIndexViewModel
            {
                Users = filtered.OrderBy(x => x.FullName).ToList(),
                Roles = ManagedRoles.ToList(),
                Search = search,
                RoleFilter = role,
                StatusFilter = status,
                ActiveUsers = activeCount,
                LockedUsers = lockedCount,
                InactiveUsers = inactiveCount
            };

            return View(model);
        }

        [HttpGet]
        public IActionResult Create() => View(new CreateUserViewModel
        {
            Roles = ManagedRoles.ToList(),
            Role = "Sales Staff"
        });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateUserViewModel model)
        {
            model.Roles = ManagedRoles.ToList();
            if (!ModelState.IsValid) return View(model);
            if (!ManagedRoles.Contains(model.Role))
            {
                ModelState.AddModelError(nameof(model.Role), "Select a valid system role.");
                return View(model);
            }
            if (!await _roleManager.RoleExistsAsync(model.Role))
            {
                ModelState.AddModelError(nameof(model.Role), "The selected role has not been configured.");
                return View(model);
            }

            var user = new ApplicationUser
            {
                FullName = model.FullName.Trim(),
                Email = model.Email.Trim(),
                UserName = model.Email.Trim(),
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            var created = await _userManager.CreateAsync(user, model.Password);
            if (!created.Succeeded)
            {
                foreach (var error in created.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);
                return View(model);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, model.Role);
            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                foreach (var error in roleResult.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);
                return View(model);
            }

            await WriteAuditAsync("Create", null, $"UserId={user.Id}; Name={user.FullName}; Email={user.Email}; Role={model.Role}");
            TempData["SuccessMessage"] = $"User {user.FullName} was created with the {model.Role} role.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(string id, bool isActive)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound();

            if (user.Id == User.FindFirstValue(ClaimTypes.NameIdentifier))
            {
                TempData["ErrorMessage"] = "You cannot deactivate your own account.";
                return RedirectToAction(nameof(Index));
            }

            var roles = await _userManager.GetRolesAsync(user);
            if (!isActive && roles.Contains("Owner"))
            {
                var ownerAccounts = await _userManager.GetUsersInRoleAsync("Owner");
                var activeOwners = ownerAccounts.Count(u => u.IsActive);
                if (activeOwners <= 1)
                {
                    TempData["ErrorMessage"] = "The last active Owner account cannot be deactivated.";
                    return RedirectToAction(nameof(Index));
                }
            }

            var previousState = user.IsActive;
            user.IsActive = isActive;
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                TempData["ErrorMessage"] = string.Join(" ", result.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Index));
            }

            await WriteAuditAsync(isActive ? "Activate" : "Deactivate", $"UserId={user.Id}; IsActive={previousState}", $"UserId={user.Id}; Name={user.FullName}; IsActive={isActive}");
            TempData["SuccessMessage"] = isActive
                ? $"Activated {user.FullName}."
                : $"Deactivated {user.FullName}. Historical records remain assigned to this account.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetRole(string id, string role)
        {
            if (!ManagedRoles.Contains(role) || !await _roleManager.RoleExistsAsync(role))
                return BadRequest("Invalid role.");

            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound();

            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var oldRoles = await _userManager.GetRolesAsync(user);
            if (user.Id == currentUserId && oldRoles.Contains("Owner") && role != "Owner")
            {
                TempData["ErrorMessage"] = "You cannot remove the Owner role from your own account.";
                return RedirectToAction(nameof(Index));
            }

            if (oldRoles.Contains("Owner") && role != "Owner")
            {
                var ownerAccounts = await _userManager.GetUsersInRoleAsync("Owner");
                var activeOwners = ownerAccounts.Count(u => u.IsActive);
                if (activeOwners <= 1)
                {
                    TempData["ErrorMessage"] = "The last active Owner cannot be demoted.";
                    return RedirectToAction(nameof(Index));
                }
            }

            if (!oldRoles.Contains(role))
            {
                var addResult = await _userManager.AddToRoleAsync(user, role);
                if (!addResult.Succeeded)
                {
                    TempData["ErrorMessage"] = string.Join(" ", addResult.Errors.Select(e => e.Description));
                    return RedirectToAction(nameof(Index));
                }
            }

            var removeRoles = oldRoles.Where(r => r != role).ToList();
            if (removeRoles.Count > 0)
            {
                var removeResult = await _userManager.RemoveFromRolesAsync(user, removeRoles);
                if (!removeResult.Succeeded)
                {
                    TempData["ErrorMessage"] = string.Join(" ", removeResult.Errors.Select(e => e.Description));
                    return RedirectToAction(nameof(Index));
                }
            }

            await WriteAuditAsync("ChangeRole", $"UserId={user.Id}; Roles={string.Join(",", oldRoles)}", $"UserId={user.Id}; Role={role}");
            TempData["SuccessMessage"] = $"Updated {user.FullName}'s role to {role}.";
            return RedirectToAction(nameof(Index));
        }

        private Task WriteAuditAsync(string action, string? oldValue, string? newValue)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Task.CompletedTask;

            return _auditLogFacade.AddAuditLogAsync(new AuditLog
            {
                UserId = userId,
                Entity = "User",
                Action = action,
                OldValue = oldValue,
                NewValue = newValue,
                CreatedAt = DateTime.UtcNow
            });
        }

    }
}