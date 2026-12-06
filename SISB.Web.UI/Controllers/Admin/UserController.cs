
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;
using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner")]
    public class UserController : Controller
    {
        private static readonly string[] AllowedRoles =
        {
            "Owner",
            "Manager",
            "Sales Staff"
        };

        private readonly IUserManagementFacade _users;
        private readonly UserManager<ApplicationUser> _userManager;

        public UserController(
            IUserManagementFacade users,
            UserManager<ApplicationUser> userManager)
        {
            _users = users;
            _userManager = userManager;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? role,
            string? status,
            int page = 1)
        {
            var users = await _users.GetAllAsync();
            var rows = new List<UserRowViewModel>();

            var currentUserId = _userManager.GetUserId(User);

            foreach (var user in users)
            {
                var roles = await _users.GetRolesAsync(user);

                rows.Add(new UserRowViewModel
                {
                    Id = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? "",
                    Role = roles.FirstOrDefault() ?? "Unassigned",
                    IsActive = user.IsActive,
                    IsLockedOut = await _users.IsLockedOutAsync(user),
                    LockoutEnd = await _users.GetLockoutEndDateAsync(user),
                    IsCurrentUser = user.Id == currentUserId
                });
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();

                rows = rows.Where(x =>
                    x.FullName.Contains(
                        term,
                        StringComparison.OrdinalIgnoreCase) ||
                    x.Email.Contains(
                        term,
                        StringComparison.OrdinalIgnoreCase)
                ).ToList();
            }

            if (!string.IsNullOrWhiteSpace(role))
            {
                rows = rows.Where(x => x.Role == role).ToList();
            }

            if (status == "Active")
            {
                rows = rows.Where(x =>
                    x.IsActive && !x.IsLockedOut).ToList();
            }
            else if (status == "Inactive")
            {
                rows = rows.Where(x => !x.IsActive).ToList();
            }
            else if (status == "Locked")
            {
                rows = rows.Where(x => x.IsLockedOut).ToList();
            }

            ViewBag.Search = search;
            ViewBag.SelectedRole = role;
            ViewBag.SelectedStatus = status;
            ViewBag.Roles = AllowedRoles;

            ViewBag.TotalUsers = users.Count;
            ViewBag.ActiveUsers = users.Count(x => x.IsActive);
            ViewBag.InactiveUsers = users.Count(x => !x.IsActive);
            ViewBag.LockedUsers = rows.Count(x => x.IsLockedOut);

            const int pageSize = 10;
            var totalPages = Math.Max(1, (int)Math.Ceiling(rows.Count / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);

            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = rows.Count;
            ViewBag.TotalPages = totalPages;

            return View(rows
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList());
        }

        [HttpGet]
        public IActionResult Create()
        {
            return View(new UserCreateViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(UserCreateViewModel model)
        {
            if (!ModelState.IsValid ||
                !AllowedRoles.Contains(model.Role))
            {
                if (!AllowedRoles.Contains(model.Role))
                {
                    ModelState.AddModelError(
                        nameof(model.Role),
                        "Select a valid role.");
                }

                return View(model);
            }

            var user = new ApplicationUser
            {
                FullName = model.FullName.Trim(),
                Email = model.Email.Trim(),
                UserName = model.Email.Trim(),
                IsActive = true,
                EmailConfirmed = true
            };

            var result = await _users.CreateAsync(
                user,
                model.Password,
                model.Role);

            if (!result.Succeeded)
            {
                AddErrors(result);
                return View(model);
            }

            TempData["Success"] =
                "User created and role assigned.";

            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(string id)
        {
            var user = await _users.GetByIdAsync(id);

            if (user == null)
                return NotFound();

            var roles = await _users.GetRolesAsync(user);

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
            if (!ModelState.IsValid ||
                !AllowedRoles.Contains(model.Role))
            {
                if (!AllowedRoles.Contains(model.Role))
                {
                    ModelState.AddModelError(
                        nameof(model.Role),
                        "Select a valid role.");
                }

                return View(model);
            }

            var result = await _users.UpdateAsync(
                model.Id,
                model.FullName,
                model.Email,
                model.Role,
                model.IsActive,
                _userManager.GetUserId(User));

            if (!result.Succeeded)
            {
                AddErrors(result);
                return View(model);
            }

            TempData["Success"] = "User updated.";

            return RedirectToAction(nameof(Index));
        }

        // ACTIVATE / DEACTIVATE / REACTIVATE
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(
            string id,
            bool active)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                TempData["Error"] = "Invalid user ID.";
                return RedirectToAction(nameof(Index));
            }

            var currentUserId = _userManager.GetUserId(User);

            var result = await _users.SetActiveAsync(
                id,
                active,
                currentUserId);

            if (!result.Succeeded)
            {
                TempData["Error"] = string.Join(
                    "; ",
                    result.Errors.Select(e => e.Description));

                return RedirectToAction(nameof(Index));
            }

            TempData["Success"] = active
                ? "User reactivated successfully."
                : "User deactivated successfully.";

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Unlock(string id)
        {
            var result = await _users.UnlockAsync(id);

            if (!result.Succeeded)
            {
                TempData["Error"] = string.Join(
                    "; ",
                    result.Errors.Select(e => e.Description));

                return RedirectToAction(nameof(Index));
            }

            TempData["Success"] = "Account unlocked.";

            return RedirectToAction(nameof(Index));
        }

        private void AddErrors(IdentityResult result)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError("", error.Description);
            }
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
