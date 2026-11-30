using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager")]
    public class SupplierController : Controller
    {
        private readonly ISupplierFacade _supplierFacade;

        public SupplierController(ISupplierFacade supplierFacade) =>
            _supplierFacade = supplierFacade;

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search, string? paymentTerms, bool showInactive = false)
        {
            var all = await _supplierFacade.GetSuppliersAsync();

            ViewBag.TotalSuppliers = all.Count;
            ViewBag.ActiveSuppliers = all.Count(s => s.IsActive);
            ViewBag.TotalPayable = all.Where(s => s.Balance > 0).Sum(s => s.Balance);
            ViewBag.SuppliersWithDue = all.Count(s => s.Balance > 0);
            ViewBag.AverageLeadTime = all.Count == 0 ? 0 : all.Average(s => s.LeadTimeDays);

            var suppliers = all.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                suppliers = suppliers.Where(s =>
                    s.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (s.Phone?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
            }
            if (!string.IsNullOrWhiteSpace(paymentTerms))
                suppliers = suppliers.Where(s => s.PaymentTerms == paymentTerms);
            if (!showInactive)
                suppliers = suppliers.Where(s => s.IsActive);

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
            if (supplier.LeadTimeDays < 0)
                ModelState.AddModelError(nameof(supplier.LeadTimeDays), "Lead time cannot be negative.");

            if (!ModelState.IsValid)
                return View(supplier);

            supplier.Name = supplier.Name.Trim();
            supplier.Phone = supplier.Phone?.Trim();
            supplier.Email = supplier.Email?.Trim();
            supplier.Address = supplier.Address?.Trim();
            supplier.Balance = 0m;
            supplier.IsActive = true;

            await _supplierFacade.AddSupplierAsync(supplier);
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
            if (supplier.LeadTimeDays < 0)
                ModelState.AddModelError(nameof(supplier.LeadTimeDays), "Lead time cannot be negative.");

            if (!ModelState.IsValid)
                return View(supplier);

            var updated = await _supplierFacade.UpdateSupplierAsync(supplier);
            if (!updated) return NotFound();

            TempData["Success"] = "Supplier updated successfully.";
            return RedirectToAction(nameof(Index), new { showInactive = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(int id, bool isActive)
        {
            var updated = await _supplierFacade.SetSupplierActiveAsync(id, isActive);
            if (!updated) return NotFound();

            TempData["Success"] = isActive ? "Supplier reactivated." : "Supplier deactivated.";
            return RedirectToAction(nameof(Index), new { showInactive = true });
        }
    }
}
