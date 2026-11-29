using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.ViewModels;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager")]
    public class PurchaseController : Controller
    {
        private readonly IPurchaseOrderFacade _purchaseFacade;
        private readonly IProductFacade _productFacade;
        private readonly ISupplierFacade _supplierFacade;
        private readonly IAuditLogFacade _auditLogFacade;

        public PurchaseController(
            IPurchaseOrderFacade purchaseFacade,
            IProductFacade productFacade,
            ISupplierFacade supplierFacade,
            IAuditLogFacade auditLogFacade)
        {
            _purchaseFacade = purchaseFacade;
            _productFacade = productFacade;
            _supplierFacade = supplierFacade;
            _auditLogFacade = auditLogFacade;
        }

        // =========================================
        // READ - PURCHASE ORDER LIST
        // =========================================
        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? status,
            int? supplierId)
        {
            var allOrders = await _purchaseFacade.GetPurchaseOrdersAsync();
            var orders = allOrders;

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();

                orders = orders.Where(x =>
                    (!string.IsNullOrEmpty(x.PoNumber) &&
                     x.PoNumber.Contains(search,
                         StringComparison.OrdinalIgnoreCase)) ||
                    (x.Supplier != null &&
                     x.Supplier.Name.Contains(search,
                         StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(status) &&
                Enum.TryParse<PurchaseOrderStatus>(
                    status, true, out var parsedStatus))
            {
                orders = orders
                    .Where(x => x.Status == parsedStatus)
                    .ToList();
            }

            if (supplierId.HasValue && supplierId.Value > 0)
            {
                orders = orders
                    .Where(x => x.SupplierId == supplierId.Value)
                    .ToList();
            }

            var today = DateOnly.FromDateTime(DateTime.Today);

            ViewBag.TotalOrders = allOrders.Count;

            ViewBag.AwaitingAmount = allOrders
                .Where(x => x.Status == PurchaseOrderStatus.Approved ||
                            x.Status == PurchaseOrderStatus.PartiallyReceived)
                .Sum(x => x.TotalAmount);

            ViewBag.LateOrders = allOrders.Count(x =>
                (x.Status == PurchaseOrderStatus.Approved ||
                 x.Status == PurchaseOrderStatus.PartiallyReceived) &&
                x.ExpectedDate.HasValue &&
                x.ExpectedDate.Value < today);

            // This is the value of received goods, not the actual unpaid balance.
            ViewBag.ReceivedOrderValue = allOrders
                .Where(x => x.Status == PurchaseOrderStatus.Received ||
                            x.Status == PurchaseOrderStatus.PartiallyReceived)
                .Sum(x => x.TotalAmount);

            ViewBag.Search = search;
            ViewBag.Status = status;
            ViewBag.SupplierId = supplierId;
            ViewBag.Suppliers = await _supplierFacade.GetSuppliersAsync();

            return View(orders);
        }

        // =========================================
        // CREATE - GET
        // =========================================
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadDropdowns();

            return View("Form", new PurchaseOrderViewModel
            {
                ExpectedDate = DateOnly.FromDateTime(
                    DateTime.Today.AddDays(7)),
                Items = new List<PurchaseOrderItemViewModel>
                {
                    new()
                }
            });
        }

        // =========================================
        // CREATE - POST
        // =========================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            PurchaseOrderViewModel model)
        {
            RemoveEmptyItems(model);

            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View("Form", model);
            }

            var supplier = await _supplierFacade
                .GetSupplierByIdAsync(model.SupplierId);

            if (supplier == null || !supplier.IsActive)
            {
                ModelState.AddModelError(
                    nameof(model.SupplierId),
                    "Select an active supplier.");

                await LoadDropdowns();
                return View("Form", model);
            }

            var items = await BuildItems(model);

            if (items == null)
            {
                await LoadDropdowns();
                return View("Form", model);
            }

            var userId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
            {
                ModelState.AddModelError(
                    "",
                    "The current user could not be identified.");

                await LoadDropdowns();
                return View("Form", model);
            }

            var order = new PurchaseOrder
            {
                PoNumber = await GeneratePoNumber(),
                SupplierId = model.SupplierId,
                OrderDate = DateTime.Now,
                ExpectedDate = model.ExpectedDate,
                CreatedBy = userId,
                Status = model.ActionType == "Approve"
                    ? PurchaseOrderStatus.Approved
                    : PurchaseOrderStatus.Draft,
                TotalAmount = items.Sum(x =>
                    x.QtyOrdered * x.UnitCost),
                Items = items
            };

            await _purchaseFacade.AddPurchaseOrderAsync(order);
            await WriteAuditAsync(order.Status == PurchaseOrderStatus.Approved ? "CreateAndApprove" : "Create", null,
                $"PurchaseOrderId={order.PurchaseOrderId}; PO={order.PoNumber}; SupplierId={order.SupplierId}; Total={order.TotalAmount:N2}; Status={order.Status}");

            TempData["Success"] =
                "Purchase order created successfully.";

            return RedirectToAction(nameof(Index));
        }

        // =========================================
        // EDIT - GET
        // =========================================
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var order = await _purchaseFacade
                .GetPurchaseOrderByIdAsync(id);

            if (order == null)
                return NotFound();

            if (order.Status != PurchaseOrderStatus.Draft)
            {
                TempData["Error"] =
                    "Only draft orders can be edited.";

                return RedirectToAction(nameof(Index));
            }

            await LoadDropdowns();

            var model = new PurchaseOrderViewModel
            {
                PurchaseOrderId = order.PurchaseOrderId,
                PoNumber = order.PoNumber,
                SupplierId = order.SupplierId,
                ExpectedDate = order.ExpectedDate,

                Items = order.Items.Select(x =>
                    new PurchaseOrderItemViewModel
                    {
                        PurchaseOrderItemId = x.PurchaseOrderItemId,
                        ProductId = x.ProductId,
                        QtyOrdered = x.QtyOrdered,
                        UnitCost = x.UnitCost
                    }).ToList()
            };

            return View("Form", model);
        }

        // =========================================
        // UPDATE - POST
        // =========================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            PurchaseOrderViewModel model)
        {
            RemoveEmptyItems(model);

            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View("Form", model);
            }

            var order = await _purchaseFacade
                .GetPurchaseOrderByIdAsync(model.PurchaseOrderId);

            if (order == null)
                return NotFound();

            if (order.Status != PurchaseOrderStatus.Draft)
            {
                TempData["Error"] =
                    "Only draft orders can be updated.";

                return RedirectToAction(nameof(Index));
            }

            var supplier = await _supplierFacade
                .GetSupplierByIdAsync(model.SupplierId);

            if (supplier == null || !supplier.IsActive)
            {
                ModelState.AddModelError(
                    nameof(model.SupplierId),
                    "Select an active supplier.");

                await LoadDropdowns();
                return View("Form", model);
            }

            var items = await BuildItems(model);

            if (items == null)
            {
                await LoadDropdowns();
                return View("Form", model);
            }

            var update = new PurchaseOrder
            {
                PurchaseOrderId = order.PurchaseOrderId,
                SupplierId = model.SupplierId,
                ExpectedDate = model.ExpectedDate,
                Items = items
            };

            await _purchaseFacade.UpdatePurchaseOrderAsync(update);
            await WriteAuditAsync("Update", $"PO={order.PoNumber}; SupplierId={order.SupplierId}; Total={order.TotalAmount:N2}",
                $"PO={order.PoNumber}; SupplierId={model.SupplierId}; Total={items.Sum(x => x.QtyOrdered * x.UnitCost):N2}");

            TempData["Success"] =
                "Purchase order updated successfully.";

            return RedirectToAction(nameof(Index));
        }

        // =========================================
        // DETAILS
        // =========================================
        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var order = await _purchaseFacade
                .GetPurchaseOrderByIdAsync(id);

            if (order == null)
                return NotFound();

            return View(order);
        }

        // =========================================
        // APPROVE
        // =========================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Approve(int id)
        {
            var order = await _purchaseFacade
                .GetPurchaseOrderByIdAsync(id);

            if (order == null)
                return NotFound();

            if (order.Status != PurchaseOrderStatus.Draft)
            {
                TempData["Error"] =
                    "Only draft orders can be approved.";

                return RedirectToAction(nameof(Index));
            }

            if (order.Items == null || !order.Items.Any())
            {
                TempData["Error"] =
                    "An order must contain products before approval.";

                return RedirectToAction(nameof(Index));
            }

            order.Status = PurchaseOrderStatus.Approved;

            await _purchaseFacade.UpdatePurchaseOrderAsync(order);
            await WriteAuditAsync("Approve", $"PO={order.PoNumber}; Status=Draft", $"PO={order.PoNumber}; Status=Approved; Total={order.TotalAmount:N2}");

            TempData["Success"] =
                "Purchase order approved successfully.";

            return RedirectToAction(nameof(Index));
        }

        // =========================================
        // CANCEL
        // =========================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id)
        {
            var order = await _purchaseFacade
                .GetPurchaseOrderByIdAsync(id);

            if (order == null)
                return NotFound();

            if (order.Status != PurchaseOrderStatus.Draft &&
                order.Status != PurchaseOrderStatus.Approved)
            {
                TempData["Error"] =
                    "This order cannot be cancelled in its current status.";

                return RedirectToAction(nameof(Index));
            }

            if (order.GoodsReceipts.Any())
            {
                TempData["Error"] =
                    "An order with goods receipts cannot be cancelled.";

                return RedirectToAction(nameof(Index));
            }

            var previousStatus = order.Status;
            order.Status = PurchaseOrderStatus.Cancelled;

            await _purchaseFacade.UpdatePurchaseOrderAsync(order);
            await WriteAuditAsync("Cancel", $"PO={order.PoNumber}; Status={previousStatus}", $"PO={order.PoNumber}; Status=Cancelled");

            TempData["Success"] =
                "Purchase order cancelled successfully.";

            return RedirectToAction(nameof(Index));
        }

        // =========================================
        // DELETE
        // =========================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var order = await _purchaseFacade
                .GetPurchaseOrderByIdAsync(id);

            if (order == null)
                return NotFound();

            if (order.Status != PurchaseOrderStatus.Draft)
            {
                TempData["Error"] =
                    "Only draft orders can be deleted.";

                return RedirectToAction(nameof(Index));
            }

            if (order.GoodsReceipts.Any() || order.Payments.Any())
            {
                TempData["Error"] =
                    "An order with receipts or payments cannot be deleted.";

                return RedirectToAction(nameof(Index));
            }

            await _purchaseFacade.DeletePurchaseOrderAsync(id);
            await WriteAuditAsync("Delete", $"PO={order.PoNumber}; SupplierId={order.SupplierId}; Total={order.TotalAmount:N2}", null);

            TempData["Success"] =
                "Purchase order deleted successfully.";

            return RedirectToAction(nameof(Index));
        }

        // =========================================
        // LOAD SUPPLIER AND PRODUCT DROPDOWNS
        // =========================================
        private async Task LoadDropdowns()
        {
            ViewBag.Suppliers = (await _supplierFacade
                .GetSuppliersAsync())
                .Where(x => x.IsActive)
                .ToList();

            ViewBag.Products = (await _productFacade
                .GetProductsAsync())
                .Where(x => x.IsActive)
                .ToList();
        }

        // =========================================
        // BUILD PURCHASE ORDER ITEMS
        // =========================================
        private async Task<List<PurchaseOrderItem>?> BuildItems(
            PurchaseOrderViewModel model)
        {
            var result = new List<PurchaseOrderItem>();

            foreach (var item in model.Items)
            {
                if (item.QtyOrdered <= 0 || item.QtyOrdered != decimal.Truncate(item.QtyOrdered))
                {
                    ModelState.AddModelError(string.Empty, "Purchase quantity must be a positive whole number.");
                    return null;
                }

                var product = await _productFacade
                    .GetProductByIdAsync(item.ProductId);

                if (product == null || !product.IsActive)
                {
                    ModelState.AddModelError(
                        "",
                        "One or more selected products are unavailable.");

                    return null;
                }

                result.Add(new PurchaseOrderItem
                {
                    PurchaseOrderItemId = item.PurchaseOrderItemId,
                    ProductId = item.ProductId,
                    QtyOrdered = item.QtyOrdered,
                    UnitCost = item.UnitCost
                });
            }

            return result;
        }

        // =========================================
        // REMOVE EMPTY ITEM ROWS
        // =========================================
        private static void RemoveEmptyItems(
            PurchaseOrderViewModel model)
        {
            model.Items ??= new List<PurchaseOrderItemViewModel>();

            model.Items = model.Items
                .Where(x => x.ProductId > 0)
                .ToList();
        }

        // =========================================
        // GENERATE PURCHASE ORDER NUMBER
        // =========================================
        private Task<string> GeneratePoNumber()
        {
            var number = $"PO-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
            return Task.FromResult(number);
        }

        private Task WriteAuditAsync(string action, string? oldValue, string? newValue)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Task.CompletedTask;

            return _auditLogFacade.AddAuditLogAsync(new AuditLog
            {
                UserId = userId,
                Entity = "PurchaseOrder",
                Action = action,
                OldValue = oldValue,
                NewValue = newValue,
                CreatedAt = DateTime.UtcNow
            });
        }

    }
}