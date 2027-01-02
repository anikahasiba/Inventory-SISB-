using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Facade.Implementation;

namespace SISB.Web.UI.Controllers.Admin
{
[Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager")]
    public class SupplierController : Controller
    {
        private readonly ISupplierFacade _supplierFacade;
        private readonly IPurchaseOrderFacade _purchaseOrderFacade;
        private readonly ISupplierPaymentFacade _supplierPaymentFacade;

        public SupplierController(
            ISupplierFacade supplierFacade,
            IPurchaseOrderFacade purchaseOrderFacade,
            ISupplierPaymentFacade supplierPaymentFacade)
        {
            _supplierFacade = supplierFacade;
            _purchaseOrderFacade = purchaseOrderFacade;
            _supplierPaymentFacade = supplierPaymentFacade;
        }
        [HttpGet]
        public async Task<IActionResult> Index(string? search,string? paymentTerms,bool showInactive = false, int page = 1)
        {
            var suppliers = await _supplierFacade.GetSuppliersAsync();
            var purchaseOrders = await _purchaseOrderFacade.GetPurchaseOrdersAsync();
            var supplierPayments = await _supplierPaymentFacade.GetSupplierPaymentsAsync();

            // Payables are based on goods actually received, not merely ordered.
            // Only completed supplier payments reduce the outstanding balance.
            foreach (var supplier in suppliers)
            {
                var receivedValue = purchaseOrders
                    .Where(po => po.SupplierId == supplier.SupplierId)
                    .SelectMany(po => po.Items ?? new List<PurchaseOrderItem>())
                    .Sum(item => item.QtyReceived * item.UnitCost);

                var paidValue = supplierPayments
                    .Where(payment =>
                        payment.SupplierId == supplier.SupplierId &&
                        string.Equals(payment.PaymentStatus, "Completed", StringComparison.OrdinalIgnoreCase))
                    .Sum(payment => payment.Amount);

                supplier.Balance = decimal.Round(
                    receivedValue - paidValue,
                    2,
                    MidpointRounding.AwayFromZero);
            }

            // Summary calculations - before filtering
            ViewBag.TotalSuppliers = suppliers.Count;

            ViewBag.ActiveSuppliers =
                suppliers.Count(s => s.IsActive);

            ViewBag.TotalPayable =
                suppliers.Where(s => s.Balance > 0)
                         .Sum(s => s.Balance);

            ViewBag.SuppliersWithDue =
                suppliers.Count(s => s.Balance > 0);

            ViewBag.AverageLeadTime =
                suppliers.Any()
                    ? suppliers.Average(s => s.LeadTimeDays)
                    : 0;

            // Search
            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();

                suppliers = suppliers
                    .Where(s =>
                        s.Name.Contains(
                            search,
                            StringComparison.OrdinalIgnoreCase) ||
                        (s.Phone != null && s.Phone.Contains(search)))
                    .ToList();
            }

            // Payment terms filter
            if (!string.IsNullOrWhiteSpace(paymentTerms))
            {
                suppliers = suppliers
                    .Where(s => s.PaymentTerms == paymentTerms)
                    .ToList();
            }

            // Active / Inactive filter
            if (!showInactive)
            {
                suppliers = suppliers
                    .Where(s => s.IsActive)
                    .ToList();
            }

            ViewBag.Search = search;
            ViewBag.PaymentTerms = paymentTerms;
            ViewBag.ShowInactive = showInactive;
            suppliers = suppliers.OrderBy(s => s.Name).ToList();
            const int pageSize = 10;
            var totalItems = suppliers.Count;
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = totalItems;
            ViewBag.TotalPages = totalPages;
            return View(suppliers.Skip((page - 1) * pageSize).Take(pageSize).ToList());
        }
        [HttpGet]
        public IActionResult Create()
        {
            return View(new Supplier());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Supplier supplier)
        {
            NormalizeContactFields(supplier);
            RequireContactFields(supplier);

            if (!ModelState.IsValid)
                return View(supplier);

            await _supplierFacade.AddSupplierAsync(supplier);
            TempData["Success"] = "Supplier added successfully.";
            return RedirectToAction(nameof(Index));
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
        public async Task<IActionResult> Edit(Supplier supplier)
        {
            NormalizeContactFields(supplier);
            RequireContactFields(supplier);

            if (!ModelState.IsValid)
                return View(supplier);

            bool isUpdated = await _supplierFacade.UpdateSupplierAsync(supplier);

            if (!isUpdated)
                return NotFound();

            TempData["Success"] = "Supplier updated successfully.";
            return RedirectToAction(nameof(Index));
        }

        private void RequireContactFields(Supplier supplier)
        {
            // Phone is enforced by the Supplier.Phone [Required] annotation.
            if (string.IsNullOrWhiteSpace(supplier.Email))
                ModelState.AddModelError(nameof(supplier.Email), "Supplier email is required.");
        }

        private static void NormalizeContactFields(Supplier supplier)
        {
            supplier.Name = (supplier.Name ?? string.Empty).Trim();
            supplier.Phone = string.IsNullOrWhiteSpace(supplier.Phone) ? null : supplier.Phone.Trim();
            supplier.Email = string.IsNullOrWhiteSpace(supplier.Email) ? null : supplier.Email.Trim();
        }
    }
}
