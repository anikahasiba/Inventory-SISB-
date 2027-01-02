using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Web.UI.Security;

namespace SISB.Web.UI.Controllers;

public class AccountController : Controller
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;

    public AccountController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager)
    {
        _signInManager = signInManager;
        _userManager = userManager;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Register() => View(new SISB.Web.UI.ViewModels.Account.RegisterViewModel());

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(SISB.Web.UI.ViewModels.Account.RegisterViewModel model)
    {
        model.FullName = (model.FullName ?? string.Empty).Trim();
        model.Email = (model.Email ?? string.Empty).Trim();
        model.PhoneNumber = (model.PhoneNumber ?? string.Empty).Trim();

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
            foreach (var error in createResult.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        // Public registration is restricted to the least-privileged staff role.
        var roleResult = await _userManager.AddToRoleAsync(user, SisbRoles.SalesStaff);
        if (!roleResult.Succeeded)
        {
            await _userManager.DeleteAsync(user);
            foreach (var error in roleResult.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        await _userManager.UpdateSecurityStampAsync(user);
        await _signInManager.SignInAsync(user, isPersistent: false);
        TempData["Success"] = "Your Sales Staff account has been created successfully.";
        return RedirectToAction("Index", "Mysales");
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewBag.ReturnUrl = returnUrl;
        ViewBag.UserName = string.Empty;
        ViewBag.RememberMe = false;
        return View();
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(
        [FromForm(Name = "UserName")] string? userName,
        [FromForm(Name = "Password")] string? password,
        [FromForm(Name = "RememberMe")] bool rememberMe = false,
        string? returnUrl = null)
    {
        // Preserve non-sensitive form values when the login page is returned with an error.
        // Never repopulate the password field.
        ViewBag.UserName = userName ?? string.Empty;
        ViewBag.RememberMe = rememberMe;
        ViewBag.ReturnUrl = returnUrl;

        if (string.IsNullOrWhiteSpace(userName) ||
            string.IsNullOrWhiteSpace(password))
        {
            ModelState.AddModelError("", "Username/email and password are required.");
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        var login = userName.Trim();
        var user = await _userManager.FindByNameAsync(login)
            ?? await _userManager.FindByEmailAsync(login);

        if (user == null)
        {
            ModelState.AddModelError("", "Invalid username/email or password.");
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        if (!user.IsActive)
        {
            ModelState.AddModelError("", "This account is inactive. Contact the system Owner.");
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        var roles = await _userManager.GetRolesAsync(user);
        if (!roles.Any(SisbRoles.IsSupported) &&
            !(roles.Contains(SisbRoles.Supplier, StringComparer.Ordinal) && user.SupplierId.HasValue))
        {
            ModelState.AddModelError("", "This account has no valid SISB role. Contact the system Owner.");
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        var result = await _signInManager.PasswordSignInAsync(
            user,
            password,
            rememberMe,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            if (roles.Contains(SisbRoles.Owner, StringComparer.Ordinal))
                return RedirectToAction("Index", "Dashboard");

            if (roles.Contains(SisbRoles.Manager, StringComparer.Ordinal))
                return RedirectToAction("Index", "MDashboard");

            if (roles.Contains(SisbRoles.Supplier, StringComparer.Ordinal) && user.SupplierId.HasValue)
                return RedirectToAction("Index", "SupplierPortal");

            return RedirectToAction("Index", "Mysales");
        }

        if (result.IsLockedOut)
            ModelState.AddModelError("", "Your account is temporarily locked. Please try again later.");
        else if (result.IsNotAllowed)
            ModelState.AddModelError("", "You are not allowed to sign in. Contact the system Owner.");
        else
            ModelState.AddModelError("", "Invalid username/email or password.");

        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult AccessDenied() => View();
}
