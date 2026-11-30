using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.ViewModels.Account;

namespace SISB.Web.UI.Controllers
{
    public class AccountController : Controller
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IEmailNotificationService _emailService;

        public AccountController(
            SignInManager<ApplicationUser> signInManager,
            UserManager<ApplicationUser> userManager,
            IEmailNotificationService emailService)
        {
            _signInManager = signInManager;
            _userManager = userManager;
            _emailService = emailService;
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult Login(string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AllowAnonymous]
        public async Task<IActionResult> Login(
            [FromForm(Name = "UserName")] string? userName,
            [FromForm(Name = "Password")] string? password,
            [FromForm(Name = "RememberMe")] bool rememberMe = false,
            string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;
            if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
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

            var isOwner = await _userManager.IsInRoleAsync(user, "Owner");
            var isManager = await _userManager.IsInRoleAsync(user, "Manager");
            var isSalesStaff = await _userManager.IsInRoleAsync(user, "Sales Staff");

            if (!isOwner && !isManager && !isSalesStaff)
            {
                ModelState.AddModelError("", "This account has no SmartStock role assigned. Contact the Owner.");
                return View();
            }

            var result = await _signInManager.PasswordSignInAsync(
                user, password, rememberMe, lockoutOnFailure: true);

            if (result.Succeeded)
            {
                if (Url.IsLocalUrl(returnUrl))
                    return Redirect(returnUrl!);

                if (isOwner)
                    return RedirectToAction("Index", "Dashboard");
                if (isManager)
                    return RedirectToAction("Index", "MDashboard");

                return RedirectToAction("Index", "Mysales");
            }

            ModelState.AddModelError("",
                result.IsLockedOut
                    ? "Your account is locked for 15 minutes after repeated failed sign-in attempts."
                    : "Invalid username/email or password.");
            return View();
        }

        // Public self-registration is disabled. The Owner provisions team accounts.
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Register() => NotFound();

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AllowAnonymous]
        public IActionResult Register(RegisterViewModel model) => NotFound();

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AllowAnonymous]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            // Keep the response generic to avoid disclosing whether an account exists.
            var user = await _userManager.FindByEmailAsync(model.Email.Trim());
            if (user != null && user.IsActive)
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                var callbackUrl = Url.Action(
                    nameof(ResetPassword), "Account",
                    new { userId = user.Id, token, email = user.Email }, Request.Scheme);

                try
                {
                    await _emailService.SendAsync(
                        user.Email!,
                        "Reset your SmartStock password",
                        $"<p>We received a request to reset your SmartStock password.</p>" +
                        $"<p><a href=\"{System.Net.WebUtility.HtmlEncode(callbackUrl)}\">Reset password</a></p>" +
                        "<p>If you did not request this, you can ignore this email.</p>");
                }
                catch (InvalidOperationException)
                {
                    ModelState.AddModelError("", "Password reset email is not configured. Contact the system administrator.");
                    return View(model);
                }
                catch
                {
                    ModelState.AddModelError("", "The reset email could not be sent. Try again later.");
                    return View(model);
                }
            }

            return RedirectToAction(nameof(ForgotPasswordConfirmation));
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ForgotPasswordConfirmation() => View();

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ResetPassword(string? userId, string? token, string? email)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
                return BadRequest();

            return View(new ResetPasswordViewModel
            {
                UserId = userId,
                Token = token,
                Email = email ?? ""
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AllowAnonymous]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await _userManager.FindByIdAsync(model.UserId);
            if (user == null || !user.IsActive)
                return RedirectToAction(nameof(ResetPasswordConfirmation));

            var result = await _userManager.ResetPasswordAsync(user, model.Token, model.Password);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError("", error.Description);
                return View(model);
            }

            await _userManager.ResetAccessFailedCountAsync(user);
            await _userManager.SetLockoutEndDateAsync(user, null);
            return RedirectToAction(nameof(ResetPasswordConfirmation));
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ResetPasswordConfirmation() => View();

        [Authorize]
        [HttpGet]
        public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var result = await _userManager.ChangePasswordAsync(
                user, model.CurrentPassword, model.NewPassword);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError("", error.Description);
                return View(model);
            }

            await _signInManager.RefreshSignInAsync(user);
            TempData["Success"] = "Password changed successfully.";
            return RedirectToAction(nameof(ChangePassword));
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult AccessDenied() => View();
    }
}
