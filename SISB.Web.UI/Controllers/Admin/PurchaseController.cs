using Microsoft.AspNetCore.Authorization;
﻿using Microsoft.AspNetCore.Mvc;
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
            int? supplierId)
        {
            var allOrders = await _purchaseFacade.GetPurchaseOrdersAsync();
            var orders = allOrders.ToList();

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

            var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(6));

            // KPI cards describe the complete purchase book, not only the filtered table.
            ViewBag.TotalOrders = allOrders.Count;

            ViewBag.AwaitingAmount = allOrders
                .Where(x => x.Status == PurchaseOrderStatus.Approved ||
                            x.Status == PurchaseOrderStatus.PartiallyReceived)
                .Sum(x => x.Items.Sum(i =>
                    Math.Max(0m, i.QtyOrdered - i.QtyReceived) * i.UnitCost));

            ViewBag.LateOrders = allOrders.Count(x =>
                (x.Status == PurchaseOrderStatus.Approved ||
                 x.Status == PurchaseOrderStatus.PartiallyReceived) &&
                x.ExpectedDate.HasValue &&
                x.ExpectedDate.Value < today);

            // This is the value of received goods, not the actual unpaid balance.
            ViewBag.ReceivedOrderValue = allOrders
                .Sum(x => x.Items.Sum(i => i.QtyReceived * i.UnitCost));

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
                    DateTime.UtcNow.AddHours(6).Date.AddDays(7)),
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

            var postedExistingIds = items
                .Where(i => i.PurchaseOrderItemId > 0)
                .Select(i => i.PurchaseOrderItemId)
                .ToList();

            if (postedExistingIds.Count != postedExistingIds.Distinct().Count() ||
                postedExistingIds.Any(id => order.Items.All(old => old.PurchaseOrderItemId != id)))
            {
                ModelState.AddModelError("", "The submitted purchase lines do not belong to this order.");
                await LoadDropdowns();
                return View("Form", model);
            }

            // Received quantities and referenced lines are historical records.
            // They cannot be removed, re-assigned to a different product, or under-ordered.
            if ((order.GoodsReceipts.Any() || order.Payments.Any()) &&
                order.SupplierId != model.SupplierId)
            {
                ModelState.AddModelError(nameof(model.SupplierId),
                    "Supplier cannot be changed after a receipt or payment has been recorded.");
                await LoadDropdowns();
                return View("Form", model);
            }

            foreach (var oldItem in order.Items.Where(i => i.QtyReceived > 0))
            {
                var submitted = items.FirstOrDefault(i =>
                    i.PurchaseOrderItemId == oldItem.PurchaseOrderItemId);

                if (submitted == null ||
                    submitted.ProductId != oldItem.ProductId ||
                    submitted.QtyOrdered < oldItem.QtyReceived ||
                    submitted.UnitCost != oldItem.UnitCost)
                {
                    ModelState.AddModelError("",
                        $"Received line for {oldItem.Product.Name} must remain; its product and unit cost are locked, and its quantity cannot be reduced below the received quantity.");
                    await LoadDropdowns();
                    return View("Form", model);
                }
            }

            foreach (var submitted in items)
            {
                if (submitted.PurchaseOrderItemId == 0)
                {
                    order.Items.Add(new PurchaseOrderItem
                    {
                        ProductId = submitted.ProductId,
                        QtyOrdered = submitted.QtyOrdered,
                        UnitCost = submitted.UnitCost,
                        QtyReceived = 0
                    });
                    continue;
                }

                var trackedItem = order.Items.First(i =>
                    i.PurchaseOrderItemId == submitted.PurchaseOrderItemId);

                if (trackedItem.QtyReceived > 0 &&
                    trackedItem.ProductId != submitted.ProductId)
                {
                    ModelState.AddModelError("",
                        "A product cannot be changed after any quantity has been received.");
                    await LoadDropdowns();
                    return View("Form", model);
                }

                trackedItem.ProductId = submitted.ProductId;
                trackedItem.QtyOrdered = submitted.QtyOrdered;
                trackedItem.UnitCost = submitted.UnitCost;
            }

            var removedItems = order.Items
                .Where(old => old.PurchaseOrderItemId > 0 &&
                    !postedExistingIds.Contains(old.PurchaseOrderItemId) &&
                    old.QtyReceived == 0)
                .ToList();

            foreach (var removed in removedItems)
                order.Items.Remove(removed);

            order.SupplierId = model.SupplierId;
            order.ExpectedDate = model.ExpectedDate;
            order.TotalAmount = order.Items.Sum(i => i.QtyOrdered * i.UnitCost);

            await _purchaseFacade.UpdatePurchaseOrderAsync(order);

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

            if (order.Items.Any(i => i.QtyOrdered <= 0 ||
                i.QtyOrdered != decimal.Truncate(i.QtyOrdered)))
            {
                TempData["Error"] = "Purchase quantities must be positive whole numbers.";
                return RedirectToAction(nameof(Index));
            }

            order.Status = PurchaseOrderStatus.Approved;

            await _purchaseFacade.UpdatePurchaseOrderAsync(order);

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

            if (order.GoodsReceipts.Any() || order.Payments.Any())
            {
                TempData["Error"] =
                    "An order with receipts or supplier payments cannot be cancelled.";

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

            // If this was generated from Smart Reorder, reopening the suggestion
            // prevents a converted row from pointing to a deleted purchase order.
            foreach (var suggestion in order.ReorderSuggestions.ToList())
            {
                suggestion.Status = ReorderSuggestionStatus.Open;
                suggestion.PurchaseOrderId = null;
                suggestion.PurchaseOrder = null;
                order.ReorderSuggestions.Remove(suggestion);
            }

            if (order.ReorderSuggestions.Count == 0)
                await _purchaseFacade.UpdatePurchaseOrderAsync(order);

            await _purchaseFacade.DeletePurchaseOrderAsync(id);

            TempData["Success"] =
                "Purchase order deleted successfully. Any linked reorder suggestion has been reopened.";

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

                if (item.QtyOrdered <= 0 ||
                    item.QtyOrdered != decimal.Truncate(item.QtyOrdered) ||
                    item.UnitCost <= 0)
                {
                    ModelState.AddModelError("",
                        "Purchase quantities must be positive whole numbers and unit costs must be greater than zero.");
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

            return $"PO-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}"[..40];
        }
    }
}