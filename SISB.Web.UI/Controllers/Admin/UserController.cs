using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using System.Data;
using SISB.Entities;
using SISB.Web.UI.Security;
using SISB.Web.UI.ViewModels.UserManagement;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin;

[Authorize(Roles = SisbRoles.Owner)]
public sealed class UserController : Controller
{
    private const int PageSize = 15;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _dbContext;

    public UserController(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext dbContext)
    {
        _userManager = userManager;
        _dbContext = dbContext;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        string? search,
        string? role,
        string? status,
        int page = 1)
    {
        // Supplier identities are managed in Supplier Portal Accounts because each
        // one must remain linked to its SupplierId.
        var users = await _userManager.Users
            .AsNoTracking()
            .Where(u => !u.SupplierId.HasValue)
            .OrderByDescending(u => u.CreatedAt)
            .ToListAsync();

        var rows = new List<UserListItemViewModel>(users.Count);
        foreach (var user in users)
        {
            var roles = await _userManager.GetRolesAsync(user);
            var appRoles = roles.Where(SisbRoles.IsSupported).ToList();
            var isLocked = await _userManager.IsLockedOutAsync(user);

            rows.Add(new UserListItemViewModel
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email ?? user.UserName ?? string.Empty,
                Role = appRoles.Count == 1
                    ? appRoles[0]
                    : appRoles.Count > 1 ? "Multiple roles" : "Unassigned",
                IsActive = user.IsActive,
                IsLockedOut = isLocked,
                CreatedAt = user.CreatedAt
            });
        }

        var filtered = rows.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            filtered = filtered.Where(u =>
                u.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                u.Email.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (SisbRoles.IsSupported(role))
            filtered = filtered.Where(u => u.Role == role);

        if (string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(u => u.IsActive);
        else if (string.Equals(status, "Inactive", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(u => !u.IsActive);
        else if (string.Equals(status, "Locked", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(u => u.IsActive && u.IsLockedOut);

        var filteredRows = filtered.ToList();
        var totalPages = Math.Max(1, (int)Math.Ceiling(filteredRows.Count / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var model = new UserIndexViewModel
        {
            Users = filteredRows.Skip((page - 1) * PageSize).Take(PageSize).ToList(),
            Search = search,
            Role = role,
            Status = status,
            Page = page,
            PageSize = PageSize,
            TotalPages = totalPages,
            TotalUsers = rows.Count,
            ActiveUsers = rows.Count(u => u.IsActive),
            InactiveUsers = rows.Count(u => !u.IsActive),
            LockedUsers = rows.Count(u => u.IsActive && u.IsLockedOut)
        };

        return View(model);
    }

    [HttpGet]
    public IActionResult Create() => View(new CreateUserViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateUserViewModel model)
    {
        model.Email = (model.Email ?? string.Empty).Trim();
        model.FullName = (model.FullName ?? string.Empty).Trim();
        model.PhoneNumber = (model.PhoneNumber ?? string.Empty).Trim();

        if (!SisbRoles.IsSupported(model.Role))
            ModelState.AddModelError(nameof(model.Role), "Select a valid system role.");

        if (!ModelState.IsValid)
            return View(model);

        if (await _userManager.FindByEmailAsync(model.Email) != null)
        {
            ModelState.AddModelError(nameof(model.Email), "An account with this email already exists.");
            return View(model);
        }

        var user = new ApplicationUser
        {
            FullName = model.FullName,
            Email = model.Email,
            UserName = model.Email,
            PhoneNumber = model.PhoneNumber,
            IsActive = true,
            LockoutEnabled = true,
            CreatedAt = DateTime.UtcNow
        };

        var createResult = await _userManager.CreateAsync(user, model.Password);
        if (!createResult.Succeeded)
        {
            AddIdentityErrors(createResult);
            return View(model);
        }

        var roleResult = await _userManager.AddToRoleAsync(user, model.Role);
        if (!roleResult.Succeeded)
        {
            await _userManager.DeleteAsync(user);
            AddIdentityErrors(roleResult);
            return View(model);
        }

        await _userManager.UpdateSecurityStampAsync(user);
        TempData["Success"] = $"User {user.Email} was created with the {model.Role} role.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return NotFound();

        var user = await _userManager.FindByIdAsync(id);
        if (user == null)
            return NotFound();

        var roles = await _userManager.GetRolesAsync(user);
        var appRole = roles.FirstOrDefault(SisbRoles.IsSupported) ?? string.Empty;

        ViewBag.IsCurrentUser = string.Equals(
            User.FindFirstValue(ClaimTypes.NameIdentifier), user.Id, StringComparison.Ordinal);

        return View(new EditUserViewModel
        {
            Id = user.Id,
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            PhoneNumber = user.PhoneNumber ?? string.Empty,
            Role = appRole
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(EditUserViewModel model)
    {
        // Serialize Owner-role changes so two concurrent requests cannot remove the last active Owner.
        await using var transaction =
            await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        model.Email = (model.Email ?? string.Empty).Trim();
        model.FullName = (model.FullName ?? string.Empty).Trim();
        model.PhoneNumber = (model.PhoneNumber ?? string.Empty).Trim();

        var user = await _userManager.FindByIdAsync(model.Id);
        if (user == null)
            return NotFound();

        if (!SisbRoles.IsSupported(model.Role))
            ModelState.AddModelError(nameof(model.Role), "Select a valid system role.");

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isSelf = string.Equals(currentUserId, user.Id, StringComparison.Ordinal);

        var currentRoles = await _userManager.GetRolesAsync(user);
        var currentlyOwner = currentRoles.Contains(SisbRoles.Owner, StringComparer.Ordinal);

        if (isSelf && model.Role != SisbRoles.Owner)
            ModelState.AddModelError(nameof(model.Role), "You cannot change your own Owner role.");

        if (currentlyOwner && model.Role != SisbRoles.Owner &&
            await IsLastActiveOwnerAsync(user))
        {
            ModelState.AddModelError(nameof(model.Role), "The system must always have at least one active Owner.");
        }

        var emailOwner = await _userManager.FindByEmailAsync(model.Email);
        if (emailOwner != null && emailOwner.Id != user.Id)
            ModelState.AddModelError(nameof(model.Email), "This email is already used by another account.");

        var usernameOwner = await _userManager.FindByNameAsync(model.Email);
        if (usernameOwner != null && usernameOwner.Id != user.Id)
            ModelState.AddModelError(nameof(model.Email), "This email is already used as another username.");

        if (!ModelState.IsValid)
        {
            ViewBag.IsCurrentUser = isSelf;
            return View(model);
        }

        if (!string.Equals(user.Email, model.Email, StringComparison.OrdinalIgnoreCase))
        {
            var emailResult = await _userManager.SetEmailAsync(user, model.Email);
            if (!emailResult.Succeeded)
            {
                AddIdentityErrors(emailResult);
                ViewBag.IsCurrentUser = isSelf;
                return View(model);
            }

            var nameResult = await _userManager.SetUserNameAsync(user, model.Email);
            if (!nameResult.Succeeded)
            {
                AddIdentityErrors(nameResult);
                ViewBag.IsCurrentUser = isSelf;
                return View(model);
            }
        }

        user.FullName = model.FullName;
        user.PhoneNumber = model.PhoneNumber;
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            AddIdentityErrors(updateResult);
            ViewBag.IsCurrentUser = isSelf;
            return View(model);
        }

        var requestedRole = model.Role;
        var needsRoleUpdate = currentRoles.Count != 1 ||
            !currentRoles.Contains(requestedRole, StringComparer.Ordinal);
        if (needsRoleUpdate)
        {
            if (currentRoles.Count > 0)
            {
                var removeResult = await _userManager.RemoveFromRolesAsync(user, currentRoles);
                if (!removeResult.Succeeded)
                {
                    AddIdentityErrors(removeResult);
                    ViewBag.IsCurrentUser = isSelf;
                    return View(model);
                }
            }

            var addResult = await _userManager.AddToRoleAsync(user, requestedRole);
            if (!addResult.Succeeded)
            {
                if (currentRoles.Count > 0)
                    await _userManager.AddToRolesAsync(user, currentRoles);

                AddIdentityErrors(addResult);
                ViewBag.IsCurrentUser = isSelf;
                return View(model);
            }

        }

        await _userManager.UpdateSecurityStampAsync(user);
        await transaction.CommitAsync();

        TempData["Success"] = $"User {user.Email} was updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(string id)
    {
        // Serialize active-Owner checks with the update to preserve the last-Owner invariant.
        await using var transaction =
            await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var user = await _userManager.FindByIdAsync(id);
        if (user == null)
            return NotFound();

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.Equals(currentUserId, user.Id, StringComparison.Ordinal))
        {
            TempData["Error"] = "You cannot deactivate your own account.";
            return RedirectToAction(nameof(Index));
        }

        if (user.IsActive && await IsLastActiveOwnerAsync(user))
        {
            TempData["Error"] = "You cannot deactivate the last active Owner.";
            return RedirectToAction(nameof(Index));
        }

        user.IsActive = !user.IsActive;
        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            AddIdentityErrors(result);
            return RedirectToAction(nameof(Index));
        }

        if (user.IsActive)
        {
            await _userManager.SetLockoutEndDateAsync(user, null);
            await _userManager.ResetAccessFailedCountAsync(user);
        }
        else
        {
            await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        }

        await _userManager.UpdateSecurityStampAsync(user);
        await transaction.CommitAsync();

        TempData["Success"] = user.IsActive
            ? $"User {user.Email} was activated."
            : $"User {user.Email} was deactivated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unlock(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user == null)
            return NotFound();

        if (!user.IsActive)
        {
            TempData["Error"] = "Activate this account before unlocking it.";
            return RedirectToAction(nameof(Index));
        }

        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        await _userManager.UpdateSecurityStampAsync(user);

        TempData["Success"] = $"The account {user.Email} was unlocked.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> ResetPassword(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user == null)
            return NotFound();

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.Equals(currentUserId, user.Id, StringComparison.Ordinal))
            return Forbid();

        return View(new ResetUserPasswordViewModel
        {
            Id = user.Id,
            Email = user.Email ?? string.Empty
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetUserPasswordViewModel model)
    {
        var user = await _userManager.FindByIdAsync(model.Id);
        if (user == null)
            return NotFound();

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.Equals(currentUserId, user.Id, StringComparison.Ordinal))
            return Forbid();

        if (!ModelState.IsValid)
        {
            model.Email = user.Email ?? string.Empty;
            return View(model);
        }

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var result = await _userManager.ResetPasswordAsync(user, token, model.Password);
        if (!result.Succeeded)
        {
            AddIdentityErrors(result);
            model.Email = user.Email ?? string.Empty;
            return View(model);
        }

        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        await _userManager.UpdateSecurityStampAsync(user);

        TempData["Success"] = $"Password reset successfully for {user.Email}.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> IsLastActiveOwnerAsync(ApplicationUser user)
    {
        if (!user.IsActive || !await _userManager.IsInRoleAsync(user, SisbRoles.Owner))
            return false;

        var owners = await _userManager.GetUsersInRoleAsync(SisbRoles.Owner);
        return owners.Count(u => u.IsActive) <= 1;
    }

    private void AddIdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
            ModelState.AddModelError(string.Empty, error.Description);
    }
}
