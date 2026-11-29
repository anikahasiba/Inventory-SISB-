using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.ViewModels.Payments;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager,Sales Staff")]
    public class PaymentsController : Controller
    {
        private readonly ICustomerFacade _customerFacade;
        private readonly ISaleFacade _saleFacade;
        private readonly ISupplierFacade _supplierFacade;
        private readonly IPurchaseOrderFacade _purchaseOrderFacade;
        private readonly ICustomerPaymentFacade _customerPaymentFacade;
        private readonly ISupplierPaymentFacade _supplierPaymentFacade;

        public PaymentsController(ICustomerFacade customerFacade, ISaleFacade saleFacade,
            ISupplierFacade supplierFacade, IPurchaseOrderFacade purchaseOrderFacade,
            ICustomerPaymentFacade customerPaymentFacade, ISupplierPaymentFacade supplierPaymentFacade)
        {
            _customerFacade = customerFacade;
            _saleFacade = saleFacade;
            _supplierFacade = supplierFacade;
            _purchaseOrderFacade = purchaseOrderFacade;
            _customerPaymentFacade = customerPaymentFacade;
            _supplierPaymentFacade = supplierPaymentFacade;
        }

        private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        private bool CanPaySupplier => User.IsInRole("Owner") || User.IsInRole("Manager");

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var customerPayments = await _customerPaymentFacade.GetCustomerPaymentsAsync();
            if (!CanPaySupplier)
                customerPayments = customerPayments.Where(p => p.ReceivedBy == CurrentUserId).ToList();

            var supplierPayments = CanPaySupplier
                ? await _supplierPaymentFacade.GetSupplierPaymentsAsync()
                : new List<SupplierPayment>();

            return View(new PaymentsIndexViewModel
            {
                CustomerPayments = customerPayments,
                SupplierPayments = supplierPayments,
                CustomerCollection = customerPayments.Sum(p => p.Amount),
                SupplierDisbursement = supplierPayments.Sum(p => p.Amount)
            });
        }

        [HttpGet]
        public async Task<IActionResult> CreateCustomer(int? customerId, int? saleId)
        {
            var model = new CustomerPaymentViewModel
            {
                CustomerId = customerId ?? 0,
                SaleId = saleId
            };
            await LoadCustomerOptions(model);
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> GetUnpaidInvoices(int customerId)
        {
            var customers = await _customerFacade.GetCustomersAsync();
            if (!customers.Any(c => c.CustomerId == customerId && (c.IsActive || c.DueBalance > 0)))
                return NotFound();

            var unpaidSales = await _saleFacade.GetUnpaidSalesByCustomerIdAsync(customerId);
            return Json(unpaidSales.Select(s => new
            {
                id = s.SaleId,
                invoiceNo = s.InvoiceNo,
                due = s.Total - s.PaidAmount
            }));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCustomer(CustomerPaymentViewModel model)
        {
            if (string.IsNullOrWhiteSpace(CurrentUserId)) return Unauthorized();
            if (!ModelState.IsValid)
            {
                await LoadCustomerOptions(model);
                return View(model);
            }

            try
            {
                await _customerPaymentFacade.AddCustomerPaymentAsync(new CustomerPayment
                {
                    CustomerId = model.CustomerId,
                    SaleId = model.SaleId,
                    ReceivedBy = CurrentUserId,
                    Amount = model.Amount,
                    PaymentMethod = model.PaymentMethod,
                    PaymentDate = DateTime.UtcNow,
                    ReferenceNumber = model.ReferenceNumber?.Trim()
                });
                TempData["Success"] = "Customer payment recorded and due balance updated.";
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                await LoadCustomerOptions(model);
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> CreateSupplier()
        {
            if (!CanPaySupplier) return Forbid();
            var model = new SupplierPaymentViewModel();
            await LoadSupplierOptions(model);
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> GetSupplierPurchaseOrders(int supplierId)
        {
            if (!CanPaySupplier) return Forbid();
            var suppliers = await _supplierFacade.GetSuppliersAsync();
            if (!suppliers.Any(s => s.SupplierId == supplierId && s.IsActive)) return NotFound();

            var purchaseOrders = await _purchaseOrderFacade.GetPurchaseOrdersAsync();
            var eligibleOrders = purchaseOrders
                .Where(po => po.SupplierId == supplierId &&
                    (po.Status == PurchaseOrderStatus.Received || po.Status == PurchaseOrderStatus.PartiallyReceived))
                .OrderByDescending(po => po.OrderDate)
                .Select(po => new { id = po.PurchaseOrderId, poNumber = po.PoNumber });
            return Json(eligibleOrders);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateSupplier(SupplierPaymentViewModel model)
        {
            if (!CanPaySupplier) return Forbid();
            if (string.IsNullOrWhiteSpace(CurrentUserId)) return Unauthorized();
            if (!ModelState.IsValid)
            {
                await LoadSupplierOptions(model);
                return View(model);
            }

            try
            {
                await _supplierPaymentFacade.AddSupplierPaymentAsync(new SupplierPayment
                {
                    SupplierId = model.SupplierId,
                    PurchaseOrderId = model.PurchaseOrderId,
                    CreatedBy = CurrentUserId,
                    Amount = model.Amount,
                    PaymentMethod = model.PaymentMethod,
                    PaymentDate = DateTime.UtcNow,
                    ReferenceNumber = model.ReferenceNumber?.Trim(),
                    PaymentStatus = "Completed"
                });
                TempData["Success"] = "Supplier payment recorded and payable balance reduced.";
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                await LoadSupplierOptions(model);
                return View(model);
            }
        }

        private async Task LoadCustomerOptions(CustomerPaymentViewModel model)
        {
            var customers = await _customerFacade.GetCustomersAsync();
            model.Customers = customers
                .Where(c => c.IsActive || c.DueBalance > 0)
                .OrderBy(c => c.Name)
                .Select(c => new SelectListItem
                {
                    Value = c.CustomerId.ToString(),
                    Text = c.Name + " — Due ৳" + c.DueBalance.ToString("N2")
                }).ToList();

            var unpaidSales = model.CustomerId > 0
                ? await _saleFacade.GetUnpaidSalesByCustomerIdAsync(model.CustomerId)
                : new List<Sale>();
            model.Invoices = unpaidSales.Select(s => new SelectListItem
            {
                Value = s.SaleId.ToString(),
                Text = s.InvoiceNo + " — Due ৳" + (s.Total - s.PaidAmount).ToString("N2")
            }).ToList();
        }

        private async Task LoadSupplierOptions(SupplierPaymentViewModel model)
        {
            var suppliers = await _supplierFacade.GetSuppliersAsync();
            model.Suppliers = suppliers.Where(s => s.IsActive).OrderBy(s => s.Name)
                .Select(s => new SelectListItem
                {
                    Value = s.SupplierId.ToString(),
                    Text = s.Name + " — Payable ৳" + s.Balance.ToString("N2")
                }).ToList();

            var purchaseOrders = await _purchaseOrderFacade.GetPurchaseOrdersAsync();
            model.PurchaseOrders = purchaseOrders
                .Where(po => model.SupplierId > 0 && po.SupplierId == model.SupplierId &&
                    (po.Status == PurchaseOrderStatus.Received || po.Status == PurchaseOrderStatus.PartiallyReceived))
                .OrderByDescending(po => po.OrderDate)
                .Select(po => new SelectListItem
                {
                    Value = po.PurchaseOrderId.ToString(),
                    Text = po.PoNumber + " — " + po.Supplier?.Name
                }).ToList();
        }
    }
}