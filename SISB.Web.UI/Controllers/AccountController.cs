
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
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

        // LOGIN GET
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        // LOGIN POST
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
                ModelState.AddModelError(
                    "",
                    "Username/email and password are required.");

                ViewBag.ReturnUrl = returnUrl;
                return View();
            }

            // Inactive staff must not retain access even if their password is valid.
            // First, search by username.
            var user = await _userManager.FindByNameAsync(userName.Trim());

            // If not found, search by email.
            if (user == null)
            {
                user = await _userManager.FindByEmailAsync(userName.Trim());
            }

            if (user == null || !user.IsActive)
            {
                ModelState.AddModelError(
                    "",
                    "Invalid username/email or password.");

                ViewBag.ReturnUrl = returnUrl;
                return View();
            }

            var result = await _signInManager.PasswordSignInAsync(
                user,
                password,
                rememberMe,
                lockoutOnFailure: true
            );

            if (result.Succeeded)
            {
                if (!string.IsNullOrEmpty(returnUrl) &&
                    Url.IsLocalUrl(returnUrl))
                {
                    return Redirect(returnUrl);
                }

                if (await _userManager.IsInRoleAsync(user, "Owner") ||
                    await _userManager.IsInRoleAsync(user, "Manager"))
                    return RedirectToAction("Index", "Dashboard");

                if (await _userManager.IsInRoleAsync(user, "Sales Staff"))
                    return RedirectToAction("Index", "Sales");

                if (await _userManager.IsInRoleAsync(user, "Storekeeper"))
                    return RedirectToAction("Index", "Stock");

                await _signInManager.SignOutAsync();
                ModelState.AddModelError("", "Your account does not have an assigned workspace role.");
                ViewBag.ReturnUrl = returnUrl;
                return View();
            }

            if (result.IsLockedOut)
            {
                ModelState.AddModelError(
                    "",
                    "Your account is temporarily locked. Please try again later.");
            }
            else if (result.IsNotAllowed)
            {
                ModelState.AddModelError(
                    "",
                    "You are not allowed to sign in. Please contact the administrator.");
            }
            else
            {
                ModelState.AddModelError(
                    "",
                    "Invalid username/email or password.");
            }

            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        // REGISTER GET
        [HttpGet]
        public IActionResult Register()
        {
            return View();
        }

        // REGISTER POST
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var existingUser = await _userManager.FindByEmailAsync(model.Email);

            if (existingUser != null)
            {
                ModelState.AddModelError(
                    nameof(model.Email),
                    "This email address is already registered.");

                return View(model);
            }

            var user = new ApplicationUser
            {
                FullName = model.FullName.Trim(),
                UserName = model.Email.Trim(),
                Email = model.Email.Trim(),
                IsActive = true
            };

            var result = await _userManager.CreateAsync(user, model.Password);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError("", error.Description);
                }

                return View(model);
            }

            var roleResult = await _userManager.AddToRoleAsync(
                user,
                "Sales Staff");

            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);

                foreach (var error in roleResult.Errors)
                {
                    ModelState.AddModelError("", error.Description);
                }

                return View(model);
            }

            await _signInManager.SignInAsync(user, isPersistent: false);

            return RedirectToAction("Index", "Sales");
        }

        // LOGOUT
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();

            return RedirectToAction("Login","Account");
        }

        // ACCESS DENIED
        [HttpGet]
        public IActionResult AccessDenied()
        {
            return View();
        }

    }
}
