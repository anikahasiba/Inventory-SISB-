using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Web.UI.ViewModels.Account;

namespace SISB.Web.UI.Controllers
{
    [AllowAnonymous]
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

        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(
            [FromForm(Name = "UserName")] string? userName,
            [FromForm(Name = "Password")] string? password,
            [FromForm(Name = "RememberMe")] bool rememberMe = false,
            string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;

            if (string.IsNullOrWhiteSpace(userName) ||
                string.IsNullOrWhiteSpace(password))
            {
                ModelState.AddModelError("", "Email/username and password are required.");
                return View();
            }

            var login = userName.Trim();
            var user = await _userManager.FindByNameAsync(login)
                       ?? await _userManager.FindByEmailAsync(login);

            if (user == null || !user.IsActive)
            {
                ModelState.AddModelError("", "Invalid username/email or password.");
                return View();
            }

            var result = await _signInManager.PasswordSignInAsync(
                user, password, rememberMe, lockoutOnFailure: true);

            if (result.Succeeded)
            {
                if (Url.IsLocalUrl(returnUrl))
                    return Redirect(returnUrl!);

                if (await _userManager.IsInRoleAsync(user, "Owner"))
                    return RedirectToAction("Index", "Dashboard");
                if (await _userManager.IsInRoleAsync(user, "Manager"))
                    return RedirectToAction("Index", "MDashboard");

                return RedirectToAction("Index", "Mysales");
            }

            ModelState.AddModelError("",
                result.IsLockedOut
                    ? "Your account is locked for 15 minutes after repeated failed sign-in attempts."
                    : "Invalid username/email or password.");
            return View();
        }

        // Self-registration is disabled; the Owner provisions staff accounts.
        [HttpGet]
        public IActionResult Register() => NotFound();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Register(RegisterViewModel model) => NotFound();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        public IActionResult AccessDenied() => View();
    }
}
