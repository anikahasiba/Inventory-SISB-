using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager")]
    public class SupplierController : Controller
    {
        private readonly IAuditLogFacade _auditLogFacade;
        private readonly ISupplierFacade _supplierFacade;
        private readonly IAuditLogFacade _auditLogFacade;
        public SupplierController(ISupplierFacade supplierFacade, IAuditLogFacade auditLogFacade)
        {
            _supplierFacade = supplierFacade;
            _auditLogFacade = auditLogFacade;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search, string? paymentTerms, bool showInactive = false)
        {
            var allSuppliers = await _supplierFacade.GetSuppliersAsync();
            ViewBag.TotalSuppliers = allSuppliers.Count;
            ViewBag.ActiveSuppliers = allSuppliers.Count(s => s.IsActive);
            ViewBag.TotalPayable = allSuppliers.Where(s => s.Balance > 0).Sum(s => s.Balance);
            ViewBag.SuppliersWithDue = allSuppliers.Count(s => s.Balance > 0);
            ViewBag.AverageLeadTime = allSuppliers.Count == 0 ? 0 : allSuppliers.Average(s => s.LeadTimeDays);

            var suppliers = allSuppliers.AsEnumerable();
            if (!showInactive) suppliers = suppliers.Where(s => s.IsActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                suppliers = suppliers.Where(s =>
                    s.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (s.Phone != null && s.Phone.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                    (s.Email != null && s.Email.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }
            if (!string.IsNullOrWhiteSpace(paymentTerms))
                suppliers = suppliers.Where(s => s.PaymentTerms == paymentTerms);

            ViewBag.Search = search;
            ViewBag.PaymentTerms = paymentTerms;
            ViewBag.ShowInactive = showInactive;
            return View(suppliers.OrderBy(s => s.Name).ToList());
        }

        [HttpGet]
        public IActionResult Create() => View(new Supplier { IsActive = true });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Supplier supplier)
        {
            ModelState.Remove(nameof(supplier.Balance));
            if (!ModelState.IsValid) return View(supplier);
            if (supplier.LeadTimeDays < 0)
            {
                ModelState.AddModelError(nameof(supplier.LeadTimeDays), "Lead time cannot be negative.");
                return View(supplier);
            }

            supplier.Name = supplier.Name.Trim();
            supplier.Phone = supplier.Phone?.Trim();
            supplier.Email = supplier.Email?.Trim();
            supplier.Address = supplier.Address?.Trim();
            supplier.Balance = 0;
            supplier.IsActive = true;
            await _supplierFacade.AddSupplierAsync(supplier);
            await WriteAuditAsync("Create", null, $"SupplierId={supplier.SupplierId}; Name={supplier.Name}; LeadTimeDays={supplier.LeadTimeDays}");
            TempData["Success"] = "Supplier created successfully.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var supplier = await _supplierFacade.GetSupplierByIdAsync(id);
            return supplier == null ? NotFound() : View(supplier);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Supplier supplier)
        {
            if (id != supplier.SupplierId) return BadRequest();
            ModelState.Remove(nameof(supplier.Balance));
            if (!ModelState.IsValid) return View(supplier);
            if (supplier.LeadTimeDays < 0)
            {
                ModelState.AddModelError(nameof(supplier.LeadTimeDays), "Lead time cannot be negative.");
                return View(supplier);
            }

            if (await _supplierFacade.GetSupplierByIdAsync(id) == null) return NotFound();
            var existing = await _supplierFacade.GetSupplierByIdAsync(id);
            if (existing == null) return NotFound();
            var oldValue = $"Name={existing.Name}; PaymentTerms={existing.PaymentTerms}; LeadTimeDays={existing.LeadTimeDays}; IsActive={existing.IsActive}";
            if (!await _supplierFacade.UpdateSupplierAsync(supplier)) return NotFound();
            await WriteAuditAsync("Update", oldValue, $"Name={supplier.Name}; PaymentTerms={supplier.PaymentTerms}; LeadTimeDays={supplier.LeadTimeDays}; IsActive={supplier.IsActive}");
            TempData["Success"] = "Supplier details updated. Outstanding balance was preserved.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(int id, bool isActive)
        {
            var supplier = await _supplierFacade.GetSupplierByIdAsync(id);
            if (supplier == null) return NotFound();
            var previousState = supplier.IsActive;
            supplier.IsActive = isActive;
            if (!await _supplierFacade.UpdateSupplierAsync(supplier)) return NotFound();
            await WriteAuditAsync(isActive ? "Activate" : "Deactivate", $"IsActive={previousState}", $"IsActive={isActive}; SupplierId={id}; Name={supplier.Name}");
            TempData["Success"] = isActive ? "Supplier reactivated." : "Supplier deactivated. Historical purchase records were retained.";
            return RedirectToAction(nameof(Index), new { showInactive = !isActive });
        }

        private Task WriteAuditAsync(string action, string? oldValue, string? newValue)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Task.CompletedTask;

            return _auditLogFacade.AddAuditLogAsync(new AuditLog
            {
                UserId = userId,
                Entity = "Supplier",
                Action = action,
                OldValue = oldValue,
                NewValue = newValue,
                CreatedAt = DateTime.UtcNow
            });
        }

    }
}