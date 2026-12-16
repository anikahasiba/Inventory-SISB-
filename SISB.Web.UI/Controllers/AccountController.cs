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
    public IActionResult Login(string? returnUrl = null)
    {
        ViewBag.ReturnUrl = returnUrl;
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
        if (!roles.Any(SisbRoles.IsSupported))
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

    // New staff accounts are created only by an authenticated Owner.
    // Public self-registration would otherwise grant every visitor a Sales Staff account.
    [AllowAnonymous]
    [HttpGet]
    public IActionResult Register() => NotFound();

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Register() => NotFound();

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
