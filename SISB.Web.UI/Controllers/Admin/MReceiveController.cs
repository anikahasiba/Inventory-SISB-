using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.ViewModels;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager")]

    public class MReceiveController : Controller
    {
        private readonly IGoodsReceiptFacade _goodsReceiptFacade;
        private readonly IPurchaseOrderFacade _purchaseOrderFacade;

        public MReceiveController(
            IGoodsReceiptFacade goodsReceiptFacade,
            IPurchaseOrderFacade purchaseOrderFacade)
        {
            _goodsReceiptFacade = goodsReceiptFacade;
            _purchaseOrderFacade = purchaseOrderFacade;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int page = 1, int ordersPage = 1)
        {
            var allReceipts = (await _goodsReceiptFacade.GetGoodsReceiptsAsync())
                .OrderByDescending(r => r.ReceivedAt)
                .ToList();

            var allReceivableOrders = (await _purchaseOrderFacade.GetPurchaseOrdersAsync())
                .Where(po => po.Status == PurchaseOrderStatus.Approved ||
                             po.Status == PurchaseOrderStatus.PartiallyReceived)
                .OrderByDescending(po => po.OrderDate)
                .ToList();

            const int pageSize = 10;

            var receiptPages = Math.Max(1, (int)Math.Ceiling(allReceipts.Count / (double)pageSize));
            page = Math.Clamp(page, 1, receiptPages);

            var orderPages = Math.Max(1, (int)Math.Ceiling(allReceivableOrders.Count / (double)pageSize));
            ordersPage = Math.Clamp(ordersPage, 1, orderPages);

            ViewBag.TotalReceipts = allReceipts.Count;
            ViewBag.ReceivedToday = allReceipts.Count(r => r.ReceivedAt.Date == DateTime.UtcNow.Date);
            ViewBag.TotalReceivableOrders = allReceivableOrders.Count;
            ViewBag.ReceivableOrders = allReceivableOrders
                .Skip((ordersPage - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            ViewBag.ReceiptPageNumber = page;
            ViewBag.ReceiptPageSize = pageSize;
            ViewBag.ReceiptTotalPages = receiptPages;

            ViewBag.OrdersPageNumber = ordersPage;
            ViewBag.OrdersPageSize = pageSize;
            ViewBag.OrdersTotalPages = orderPages;

            return View(allReceipts
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList());
        }

        [HttpGet]
        public async Task<IActionResult> Create(int purchaseOrderId)
        {
            var order = await _purchaseOrderFacade
                .GetPurchaseOrderByIdAsync(purchaseOrderId);

            if (order == null)
                return NotFound();

            if (order.Status != PurchaseOrderStatus.Approved &&
                order.Status != PurchaseOrderStatus.PartiallyReceived)
                return BadRequest("This purchase order cannot be received.");

            var model = new GoodsReceiptViewModel
            {
                PurchaseOrderId = order.PurchaseOrderId,
                PoNumber = order.PoNumber,
                SupplierName = order.Supplier?.Name ?? "Supplier",
                Items = order.Items
                    .Where(i => i.QtyReceived < i.QtyOrdered)
                    .Select(i => new GoodsReceiptItemViewModel
                    {
                        PurchaseOrderItemId = i.PurchaseOrderItemId,
                        ProductId = i.ProductId,
                        ProductName = i.Product.Name,
                        SKU = i.Product.SKU,
                        Unit = i.Product.Unit,
                        QtyOrdered = i.QtyOrdered,
                        QtyPreviouslyReceived = i.QtyReceived,
                        QuantityReceived = 0,
                        UnitCost = i.UnitCost
                    }).ToList()
            };

            if (!model.Items.Any())
                return BadRequest("There are no remaining items to receive.");

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(GoodsReceiptViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized("Please log in again before receiving goods.");

            var order = await _purchaseOrderFacade
                .GetPurchaseOrderByIdAsync(model.PurchaseOrderId);

            if (order == null)
                return NotFound();

            if (!ModelState.IsValid)
            {
                model.PoNumber = order.PoNumber;
                model.SupplierName = order.Supplier?.Name ?? "Supplier";
                return View(model);
            }

            var receiptItems = model.Items
                .Where(i => i.QuantityReceived > 0)
                .Select(i => new GoodsReceiptItem
                {
                    PurchaseOrderItemId = i.PurchaseOrderItemId,
                    ProductId = i.ProductId,
                    QuantityReceived = i.QuantityReceived,
                    UnitCost = i.UnitCost
                }).ToList();

            if (!receiptItems.Any())
            {
                ModelState.AddModelError("", "Enter a received quantity for at least one product.");
                model.PoNumber = order.PoNumber;
                model.SupplierName = order.Supplier?.Name ?? "Supplier";
                return View(model);
            }

            var receipt = new GoodsReceipt
            {
                PurchaseOrderId = model.PurchaseOrderId,
                ReceivedBy = userId,
                ReceivedAt = DateTime.UtcNow,
                Notes = model.Notes,
                Items = receiptItems
            };

            try
            {
                await _goodsReceiptFacade.AddGoodsReceiptAsync(receipt);
                TempData["Success"] = "Goods received successfully. Inventory has been updated.";
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError("", ex.Message);
            }

            // Reload trusted purchase-order data instead of trusting posted product details.
            model.PoNumber = order.PoNumber;
            model.SupplierName = order.Supplier?.Name ?? "Supplier";

            foreach (var item in model.Items)
            {
                var orderItem = order.Items.FirstOrDefault(
                    x => x.PurchaseOrderItemId == item.PurchaseOrderItemId);

                if (orderItem != null)
                {
                    item.ProductName = orderItem.Product.Name;
                    item.SKU = orderItem.Product.SKU;
                    item.Unit = orderItem.Product.Unit;
                    item.QtyOrdered = orderItem.QtyOrdered;
                    item.QtyPreviouslyReceived = orderItem.QtyReceived;
                    item.UnitCost = orderItem.UnitCost;
                }
            }

            return View(model);
        }
    }
}