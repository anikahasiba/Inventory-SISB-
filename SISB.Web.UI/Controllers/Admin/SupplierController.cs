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

        public SupplierController(ISupplierFacade supplierFacade)
        {
            _supplierFacade = supplierFacade;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search, string? paymentTerms, bool showInactive = false)
        {
            var allSuppliers = await _supplierFacade.GetSuppliersAsync();

            ViewBag.TotalSuppliers = allSuppliers.Count;
            ViewBag.ActiveSuppliers = allSuppliers.Count(s => s.IsActive);
            ViewBag.TotalPayable = allSuppliers.Where(s => s.Balance > 0).Sum(s => s.Balance);
            ViewBag.SuppliersWithDue = allSuppliers.Count(s => s.Balance > 0);
            ViewBag.AverageLeadTime = allSuppliers.Any() ? allSuppliers.Average(s => s.LeadTimeDays) : 0;

            var suppliers = allSuppliers.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();
                suppliers = suppliers.Where(s =>
                    s.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    (s.Phone != null && s.Phone.Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                    (s.Email != null && s.Email.Contains(search, StringComparison.OrdinalIgnoreCase)));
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
            ModelState.Remove(nameof(Supplier.Balance));
            if (supplier.LeadTimeDays < 0)
                ModelState.AddModelError(nameof(supplier.LeadTimeDays), "Lead time cannot be negative.");

            if (!ModelState.IsValid)
                return View(supplier);

            try
            {
                await _supplierFacade.AddSupplierAsync(supplier);
                TempData["Success"] = "Supplier added successfully.";
                return RedirectToAction(nameof(Index));
            }
            catch (ArgumentException ex)
            {
                ModelState.AddModelError("", ex.Message);
                return View(supplier);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var supplier = await _supplierFacade.GetSupplierByIdAsync(id);
            if (supplier == null)
                return NotFound();

            return View(supplier);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Supplier supplier)
        {
            if (id != supplier.SupplierId)
                return BadRequest();

            ModelState.Remove(nameof(Supplier.Balance));
            if (supplier.LeadTimeDays < 0)
                ModelState.AddModelError(nameof(supplier.LeadTimeDays), "Lead time cannot be negative.");

            if (!ModelState.IsValid)
                return View(supplier);

            var updated = await _supplierFacade.UpdateSupplierAsync(supplier);
            if (!updated)
                return NotFound();

            TempData["Success"] = "Supplier updated successfully.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Deactivate(int id)
        {
            var updated = await _supplierFacade.DeleteSupplierAsync(id);
            if (!updated)
                return NotFound();

            TempData["Success"] = "Supplier deactivated. Purchase history has been preserved.";
            return RedirectToAction(nameof(Index));
        }
    }
}