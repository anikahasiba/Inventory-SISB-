using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Web.UI.Security;
using SISB.Web.UI.ViewModels.SupplierPortal;

namespace SISB.Web.UI.Controllers.Admin;

[Authorize(Roles = "Owner,Manager")]
public sealed class SupplierAccessController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public SupplierAccessController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var supplierUsers = await _userManager.GetUsersInRoleAsync(SisbRoles.Supplier);
        var linkedUsers = supplierUsers.Where(u => u.SupplierId.HasValue).ToList();
        var supplierIds = linkedUsers.Select(u => u.SupplierId!.Value).Distinct().ToList();
        var suppliers = await _db.Suppliers.AsNoTracking()
            .Where(s => supplierIds.Contains(s.SupplierId))
            .ToDictionaryAsync(s => s.SupplierId);

        foreach (var user in linkedUsers)
            if (suppliers.TryGetValue(user.SupplierId!.Value, out var supplier))
                user.Supplier = supplier;

        return View(linkedUsers.OrderBy(u => u.Supplier?.Name).ToList());
    }

    [HttpGet]
    public async Task<IActionResult> Create(int? supplierId = null)
    {
        await LoadAvailableSuppliersAsync();
        return View(new SupplierAccountCreateViewModel { SupplierId = supplierId ?? 0 });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(SupplierAccountCreateViewModel model)
    {
        var supplier = await _db.Suppliers.FirstOrDefaultAsync(s =>
            s.SupplierId == model.SupplierId && s.IsActive);
        if (supplier == null)
            ModelState.AddModelError(nameof(model.SupplierId), "Select an active supplier.");

        if (supplier != null && string.IsNullOrWhiteSpace(supplier.Email))
            ModelState.AddModelError(nameof(model.SupplierId), "Add an email address to the supplier record before creating portal access.");

        if (supplier != null && await _db.Users.AnyAsync(u => u.SupplierId == supplier.SupplierId))
            ModelState.AddModelError(nameof(model.SupplierId), "This supplier already has a portal account.");

        if (supplier != null && !string.IsNullOrWhiteSpace(supplier.Email) &&
            await _userManager.FindByEmailAsync(supplier.Email.Trim()) != null)
            ModelState.AddModelError(nameof(model.SupplierId), "The supplier email is already used by another SmartStock account.");

        if (!ModelState.IsValid)
        {
            await LoadAvailableSuppliersAsync();
            return View(model);
        }

        var user = new ApplicationUser
        {
            FullName = supplier!.Name,
            Email = supplier.Email!.Trim(),
            UserName = supplier.Email.Trim(),
            PhoneNumber = supplier.Phone,
            SupplierId = supplier.SupplierId,
            IsActive = true,
            LockoutEnabled = true,
            CreatedAt = DateTime.UtcNow
        };

        var create = await _userManager.CreateAsync(user, model.Password);
        if (!create.Succeeded)
        {
            foreach (var error in create.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            await LoadAvailableSuppliersAsync();
            return View(model);
        }

        var role = await _userManager.AddToRoleAsync(user, SisbRoles.Supplier);
        if (!role.Succeeded)
        {
            await _userManager.DeleteAsync(user);
            foreach (var error in role.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            await LoadAvailableSuppliersAsync();
            return View(model);
        }

        await _userManager.UpdateSecurityStampAsync(user);
        TempData["Success"] = $"Supplier portal access created for {supplier.Name}. Share the initial password with the supplier through a secure channel.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(string id)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user == null || !await _userManager.IsInRoleAsync(user, SisbRoles.Supplier) ||
            !user.SupplierId.HasValue)
            return NotFound();

        user.IsActive = !user.IsActive;
        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            TempData["Error"] = string.Join("; ", result.Errors.Select(e => e.Description));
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
        TempData["Success"] = user.IsActive ? "Supplier portal account activated." : "Supplier portal account deactivated.";
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadAvailableSuppliersAsync()
    {
        var linkedIds = await _db.Users.Where(u => u.SupplierId.HasValue)
            .Select(u => u.SupplierId!.Value)
            .ToListAsync();

        var suppliers = await _db.Suppliers.AsNoTracking()
            .Where(s => s.IsActive && s.Email != null && !linkedIds.Contains(s.SupplierId))
            .OrderBy(s => s.Name)
            .Select(s => new { s.SupplierId, Display = s.Name + " (" + s.Email + ")" })
            .ToListAsync();

        ViewBag.Suppliers = new SelectList(suppliers, "SupplierId", "Display");
    }
}
