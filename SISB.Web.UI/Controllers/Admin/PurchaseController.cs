using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.ViewModels;
using SISB.Framework.Time;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin
{
[Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager")]
    public class PurchaseController : Controller
    {
        private readonly IPurchaseOrderFacade _purchaseFacade;
        private readonly IProductFacade _productFacade;
        private readonly ISupplierFacade _supplierFacade;

        public PurchaseController(
            IPurchaseOrderFacade purchaseFacade,
            IProductFacade productFacade,
            ISupplierFacade supplierFacade)
        {
            _purchaseFacade = purchaseFacade;
            _productFacade = productFacade;
            _supplierFacade = supplierFacade;
        }

        // =========================================
        // READ - PURCHASE ORDER LIST
        // =========================================
        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? status,
            int? supplierId,
            int page = 1)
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

            var today = DateOnly.FromDateTime(BangladeshTime.Today);

            ViewBag.TotalOrders = orders.Count;
            ViewBag.DraftOrders = allOrders.Count(x => x.Status == PurchaseOrderStatus.Draft);

            ViewBag.AwaitingAmount = orders
                .Where(x =>
                    (x.Status == PurchaseOrderStatus.Approved ||
                     x.Status == PurchaseOrderStatus.PartiallyReceived) &&
                    x.SupplierResponseStatus == "Confirmed")
                .Sum(x => x.Items.Sum(item =>
                    Math.Max(0m, item.QtyOrdered - item.QtyReceived) * item.UnitCost));

            ViewBag.LateOrders = orders.Count(x =>
                (x.Status == PurchaseOrderStatus.Approved ||
                 x.Status == PurchaseOrderStatus.PartiallyReceived) &&
                x.SupplierResponseStatus == "Confirmed" &&
                x.ExpectedDate.HasValue &&
                x.ExpectedDate.Value < today);

            // This is the value of received goods, not the actual unpaid balance.
            ViewBag.ReceivedOrderValue = orders
                .Sum(x => x.Items.Sum(item => item.QtyReceived * item.UnitCost));

            ViewBag.Search = search;
            ViewBag.Status = status;
            ViewBag.SupplierId = supplierId;
            ViewBag.Suppliers = await _supplierFacade.GetSuppliersAsync();
            orders = orders.OrderByDescending(x => x.OrderDate).ToList();
            const int pageSize = 10;
            var totalItems = orders.Count;
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = totalItems;
            ViewBag.TotalPages = totalPages;
            return View(orders.Skip((page - 1) * pageSize).Take(pageSize).ToList());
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
                    BangladeshTime.Today.AddDays(7)),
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

            if (model.Items.Count == 0)
                ModelState.AddModelError(nameof(model.Items), "Add at least one product to the purchase order.");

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
                OrderDate = DateTime.UtcNow,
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

            var isSupplierChangeRequest =
                order.Status == PurchaseOrderStatus.Approved &&
                order.SupplierResponseStatus == "ChangeRequested" &&
                !order.Items.Any(item => item.QtyReceived > 0m);

            if (order.Status != PurchaseOrderStatus.Draft && !isSupplierChangeRequest)
            {
                TempData["Error"] =
                    "Only draft orders or supplier change requests with no goods received can be edited.";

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

            var isSupplierChangeRequest =
                order.Status == PurchaseOrderStatus.Approved &&
                order.SupplierResponseStatus == "ChangeRequested" &&
                !order.Items.Any(item => item.QtyReceived > 0m);

            if (order.Status != PurchaseOrderStatus.Draft && !isSupplierChangeRequest)
            {
                TempData["Error"] =
                    "Only draft orders or supplier change requests with no goods received can be updated.";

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

            foreach (var newItem in items)
            {
                var oldItem = order.Items.FirstOrDefault(x =>
                    x.PurchaseOrderItemId == newItem.PurchaseOrderItemId &&
                    newItem.PurchaseOrderItemId > 0);

                if (oldItem != null)
                {
                    newItem.QtyReceived = oldItem.QtyReceived;
                }
            }

            order.SupplierId = model.SupplierId;
            order.ExpectedDate = model.ExpectedDate;
            order.TotalAmount = decimal.Round(items.Sum(x =>
                x.QtyOrdered * x.UnitCost), 2, MidpointRounding.AwayFromZero);
            order.Items = items;

            if (isSupplierChangeRequest)
            {
                // A revised PO must be confirmed again by the supplier before receiving.
                order.SupplierResponseStatus = "Pending";
                order.SupplierResponseReason = null;
                order.SupplierRespondedAt = null;
                order.SupplierDeliveryStatus = null;
                order.SupplierDispatchDate = null;
                order.SupplierExpectedArrivalDate = null;
                order.SupplierDeliveryReference = null;
                order.SupplierDeliveryNotes = null;
            }

            await _purchaseFacade.UpdatePurchaseOrderAsync(order);

            TempData["Success"] = isSupplierChangeRequest
                ? "Purchase order updated and sent back to the supplier for confirmation."
                : "Purchase order updated successfully.";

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

                return RedirectToAction(nameof(Details), new { id });
            }

            if (order.Supplier?.IsActive != true)
            {
                TempData["Error"] =
                    "Assign an active supplier before approving this purchase order.";

                return RedirectToAction(nameof(Details), new { id });
            }

            if (order.Items.Any(item =>
                item.QtyOrdered <= 0m ||
                item.QtyReceived < 0m ||
                item.QtyReceived > item.QtyOrdered ||
                item.UnitCost < 0m))
            {
                TempData["Error"] =
                    "Review the order lines. Quantities and unit costs must be valid before approval.";

                return RedirectToAction(nameof(Details), new { id });
            }

            // Recalculate the order total from the reviewed lines before approval.
            order.TotalAmount = decimal.Round(
                order.Items.Sum(item => item.QtyOrdered * item.UnitCost),
                2,
                MidpointRounding.AwayFromZero);
            order.Status = PurchaseOrderStatus.Approved;

            await _purchaseFacade.UpdatePurchaseOrderAsync(order);

            TempData["Success"] =
                "Purchase order approved. Record the supplier delivery through Goods Receipt to update on-hand stock.";

            return RedirectToAction(nameof(Details), new { id });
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

            order.Status = PurchaseOrderStatus.Cancelled;

            await _purchaseFacade.UpdatePurchaseOrderAsync(order);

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
        private async Task<string> GeneratePoNumber()
        {
            var orders = await _purchaseFacade.GetPurchaseOrdersAsync();

            var nextNumber = orders.Count == 0
                ? 1
                : orders.Max(x => x.PurchaseOrderId) + 1;

            return $"PO-{BangladeshTime.Today:yyyy}-{nextNumber:D4}";
        }
    }
}