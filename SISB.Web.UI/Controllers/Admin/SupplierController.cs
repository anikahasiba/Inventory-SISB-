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

        // GET: Supplier/Index
        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? paymentTerms,
            bool showInactive = false,
            int page = 1)
        {
            var all = await _supplierFacade.GetSuppliersAsync();

            // Dashboard statistics
            ViewBag.TotalSuppliers = all.Count;

            ViewBag.ActiveSuppliers =
                all.Count(s => s.IsActive);

            ViewBag.TotalPayable =
                all.Where(s => s.Balance > 0)
                   .Sum(s => s.Balance);

            ViewBag.SuppliersWithDue =
                all.Count(s => s.Balance > 0);

            ViewBag.AverageLeadTime =
                all.Count == 0
                    ? 0
                    : all.Average(s => s.LeadTimeDays);

            // Filtering
            var suppliers = all.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();

                suppliers = suppliers.Where(s =>
                    s.Name.Contains(
                        term,
                        StringComparison.OrdinalIgnoreCase)
                    ||
                    (s.Phone?.Contains(
                        term,
                        StringComparison.OrdinalIgnoreCase) ?? false));
            }

            if (!string.IsNullOrWhiteSpace(paymentTerms))
            {
                suppliers = suppliers.Where(s =>
                    s.PaymentTerms == paymentTerms);
            }

            // Show inactive suppliers when requested.
            if (!showInactive)
            {
                suppliers = suppliers.Where(s => s.IsActive);
            }

            ViewBag.Search = search;
            ViewBag.PaymentTerms = paymentTerms;
            ViewBag.ShowInactive = showInactive;

            const int pageSize = 10;
            var filteredSuppliers = suppliers.OrderBy(s => s.Name).ToList();
            var totalPages = Math.Max(1, (int)Math.Ceiling(filteredSuppliers.Count / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);

            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = filteredSuppliers.Count;
            ViewBag.TotalPages = totalPages;

            return View(filteredSuppliers
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList());
        }

        // GET: Supplier/Create
        [HttpGet]
        public IActionResult Create()
        {
            return View(new Supplier
            {
                IsActive = true
            });
        }

        // POST: Supplier/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Supplier supplier)
        {
            ModelState.Remove(nameof(supplier.Balance));

            if (supplier.LeadTimeDays < 0)
            {
                ModelState.AddModelError(
                    nameof(supplier.LeadTimeDays),
                    "Lead time cannot be negative.");
            }

            if (!ModelState.IsValid)
                return View(supplier);

            supplier.Name = supplier.Name.Trim();
            supplier.Phone = supplier.Phone?.Trim();
            supplier.Email = supplier.Email?.Trim();
            supplier.Address = supplier.Address?.Trim();

            supplier.Balance = 0m;
            supplier.IsActive = true;

            await _supplierFacade.AddSupplierAsync(supplier);

            TempData["Success"] =
                "Supplier created successfully.";

            return RedirectToAction(nameof(Index));
        }

        // GET: Supplier/Edit/5
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var supplier =
                await _supplierFacade.GetSupplierByIdAsync(id);

            if (supplier == null)
                return NotFound();

            return View(supplier);
        }

        // POST: Supplier/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id,
            Supplier supplier)
        {
            if (id != supplier.SupplierId)
                return BadRequest();

            ModelState.Remove(nameof(supplier.Balance));

            if (supplier.LeadTimeDays < 0)
            {
                ModelState.AddModelError(
                    nameof(supplier.LeadTimeDays),
                    "Lead time cannot be negative.");
            }

            if (!ModelState.IsValid)
                return View(supplier);

            var updated =
                await _supplierFacade.UpdateSupplierAsync(supplier);

            if (!updated)
                return NotFound();

            TempData["Success"] =
                "Supplier updated successfully.";

            return RedirectToAction(
                nameof(Index),
                new { showInactive = true });
        }

        // POST: Supplier/SetActive
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(
            int id,
            bool isActive)
        {
            var updated =
                await _supplierFacade.SetSupplierActiveAsync(
                    id,
                    isActive);

            if (!updated)
                return NotFound();

            TempData["Success"] = isActive
                ? "Supplier reactivated successfully."
                : "Supplier deactivated successfully.";

            return RedirectToAction(
                nameof(Index),
                new { showInactive = true });
        }
    }
}