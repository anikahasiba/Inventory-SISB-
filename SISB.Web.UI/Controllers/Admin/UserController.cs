using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner")]
    public class UserController : Controller
    {
        private static readonly string[] AllowedRoles = { "Owner", "Manager", "Sales Staff" };

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ApplicationDbContext _db;

        public UserController(UserManager<ApplicationUser> userManager, ApplicationDbContext db)
        {
            _userManager = userManager;
            _db = db;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search, string? role, string? status)
        {
            var users = await _db.Users.AsNoTracking().OrderBy(u => u.FullName).ToListAsync();
            var rows = new List<UserRowViewModel>();

            foreach (var user in users)
            {
                var roles = await _userManager.GetRolesAsync(user);
                rows.Add(new UserRowViewModel
                {
                    Id = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? "",
                    Role = roles.FirstOrDefault() ?? "Unassigned",
                    IsActive = user.IsActive,
                    IsLockedOut = await _userManager.IsLockedOutAsync(user),
                    LockoutEnd = user.LockoutEnd,
                    IsCurrentUser = user.Id == _userManager.GetUserId(User)
                });
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                rows = rows.Where(x =>
                    x.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Email.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            if (!string.IsNullOrWhiteSpace(role))
                rows = rows.Where(x => x.Role == role).ToList();

            if (status == "Active") rows = rows.Where(x => x.IsActive && !x.IsLockedOut).ToList();
            if (status == "Inactive") rows = rows.Where(x => !x.IsActive).ToList();
            if (status == "Locked") rows = rows.Where(x => x.IsLockedOut).ToList();

            ViewBag.Search = search;
            ViewBag.SelectedRole = role;
            ViewBag.SelectedStatus = status;
            ViewBag.Roles = AllowedRoles;
            ViewBag.TotalUsers = users.Count;
            ViewBag.ActiveUsers = users.Count(x => x.IsActive);
            ViewBag.InactiveUsers = users.Count(x => !x.IsActive);
            ViewBag.LockedUsers = rows.Count(x => x.IsLockedOut);

            return View(rows);
        }

        [HttpGet]
        public IActionResult Create() => View(new UserCreateViewModel());

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(UserCreateViewModel model)
        {
            if (!ModelState.IsValid || !AllowedRoles.Contains(model.Role))
                return View(model);

            var user = new ApplicationUser
            {
                FullName = model.FullName.Trim(),
                Email = model.Email.Trim(),
                UserName = model.Email.Trim(),
                IsActive = true,
                EmailConfirmed = true
            };

            var result = await _userManager.CreateAsync(user, model.Password);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError("", error.Description);
                return View(model);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, model.Role);
            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                foreach (var error in roleResult.Errors)
                    ModelState.AddModelError("", error.Description);
                return View(model);
            }

            TempData["Success"] = "User created and role assigned.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound();

            var roles = await _userManager.GetRolesAsync(user);
            return View(new UserEditViewModel
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email ?? "",
                Role = roles.FirstOrDefault() ?? "Sales Staff",
                IsActive = user.IsActive
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(UserEditViewModel model)
        {
            if (!ModelState.IsValid || !AllowedRoles.Contains(model.Role))
                return View(model);

            var user = await _userManager.FindByIdAsync(model.Id);
            if (user == null) return NotFound();

            if (user.Id == _userManager.GetUserId(User) && !model.IsActive)
            {
                ModelState.AddModelError("", "You cannot deactivate your own account.");
                return View(model);
            }

            var emailOwner = await _userManager.FindByEmailAsync(model.Email.Trim());
            if (emailOwner != null && emailOwner.Id != user.Id)
            {
                ModelState.AddModelError(nameof(model.Email), "Email is already in use.");
                return View(model);
            }

            var currentRoles = await _userManager.GetRolesAsync(user);
            var wasOwner = currentRoles.Contains("Owner");
            var willRemoveOwner = wasOwner && model.Role != "Owner";

            if (willRemoveOwner && !await HasAnotherActiveOwnerAsync(user.Id))
            {
                ModelState.AddModelError("", "At least one other active Owner must remain.");
                return View(model);
            }

            user.FullName = model.FullName.Trim();
            user.Email = model.Email.Trim();
            user.UserName = model.Email.Trim();
            user.IsActive = model.IsActive;

            var update = await _userManager.UpdateAsync(user);
            if (!update.Succeeded)
            {
                foreach (var error in update.Errors)
                    ModelState.AddModelError("", error.Description);
                return View(model);
            }

            if (currentRoles.Any())
                await _userManager.RemoveFromRolesAsync(user, currentRoles);

            var assign = await _userManager.AddToRoleAsync(user, model.Role);
            if (!assign.Succeeded)
            {
                foreach (var error in assign.Errors)
                    ModelState.AddModelError("", error.Description);
                return View(model);
            }

            TempData["Success"] = "User updated.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(string id, bool active)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound();

            if (id == _userManager.GetUserId(User) && !active)
                return BadRequest("You cannot deactivate your own account.");

            if (!active && await _userManager.IsInRoleAsync(user, "Owner") &&
                !await HasAnotherActiveOwnerAsync(user.Id))
                return BadRequest("At least one active Owner must remain.");

            user.IsActive = active;
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
                return BadRequest(string.Join("; ", result.Errors.Select(e => e.Description)));

            TempData["Success"] = active ? "User reactivated." : "User deactivated.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Unlock(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound();

            await _userManager.SetLockoutEndDateAsync(user, null);
            await _userManager.ResetAccessFailedCountAsync(user);

            TempData["Success"] = "Account unlocked.";
            return RedirectToAction(nameof(Index));
        }

        private async Task<bool> HasAnotherActiveOwnerAsync(string exceptUserId)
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

    public sealed class UserRowViewModel
    {
        public string Id { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Role { get; set; } = "";
        public bool IsActive { get; set; }
        public bool IsLockedOut { get; set; }
        public DateTimeOffset? LockoutEnd { get; set; }
        public bool IsCurrentUser { get; set; }
    }

    public sealed class UserCreateViewModel
    {
        [Required, StringLength(150)]
        public string FullName { get; set; } = "";

        [Required, EmailAddress]
        public string Email { get; set; } = "";

        [Required, MinLength(8), DataType(DataType.Password)]
        public string Password { get; set; } = "";

        [Required]
        public string Role { get; set; } = "Sales Staff";
    }

    public sealed class UserEditViewModel
    {
        [Required]
        public string Id { get; set; } = "";

        [Required, StringLength(150)]
        public string FullName { get; set; } = "";

        [Required, EmailAddress]
        public string Email { get; set; } = "";

        [Required]
        public string Role { get; set; } = "Sales Staff";

        public bool IsActive { get; set; }
    }
}
