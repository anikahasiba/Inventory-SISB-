
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Web.UI.ViewModels.Reorder;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager")]
    public class ReorderController : Controller
    {
        private readonly ApplicationDbContext _context;

        public ReorderController(ApplicationDbContext context)
        {
            _context = context;
        }

        private bool CanManage =>
            User.IsInRole("Owner") ||
            User.IsInRole("Manager");

        // -------------------------------------------------
        // INDEX
        // -------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? status)
        {
            var query = _context.ReorderSuggestions
                .Include(r => r.Product)
                .Include(r => r.Supplier)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                query = query.Where(r =>
                    r.Product.Name.Contains(search) ||
                    r.Product.SKU.Contains(search) ||
                    (r.Supplier != null &&
                     r.Supplier.Name.Contains(search)));
            }

            if (!string.IsNullOrWhiteSpace(status) &&
                Enum.TryParse<ReorderSuggestionStatus>(
                    status, true, out var parsedStatus))
            {
                query = query.Where(r => r.Status == parsedStatus);
            }

            var allSuggestions = await _context.ReorderSuggestions
                .AsNoTracking()
                .ToListAsync();

            var model = new ReorderIndexViewModel
            {
                Suggestions = await query
                    .OrderBy(r => r.Status)
                    .ThenBy(r => r.DaysOfStockLeft)
                    .ThenByDescending(r => r.GeneratedAt)
                    .ToListAsync(),

                Search = search,
                StatusFilter = status,

                TotalSuggestions = allSuggestions.Count,

                OpenSuggestions = allSuggestions.Count(r =>
                    r.Status == ReorderSuggestionStatus.Open),

                ConvertedSuggestions = allSuggestions.Count(r =>
                    r.Status == ReorderSuggestionStatus.Converted),

                DismissedSuggestions = allSuggestions.Count(r =>
                    r.Status == ReorderSuggestionStatus.Dismissed)
            };

            return View(model);
        }

        // -------------------------------------------------
        // CREATE GET
        // -------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            if (!CanManage)
                return Forbid();

            var model = new ReorderSuggestionFormViewModel
            {
                Status = ReorderSuggestionStatus.Open
            };

            await LoadDropdowns(model);

            return View(model);
        }

        // -------------------------------------------------
        // CREATE POST
        // -------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            ReorderSuggestionFormViewModel model)
        {
            if (!CanManage)
                return Forbid();

            if (!ModelState.IsValid)
            {
                await LoadDropdowns(model);
                return View(model);
            }

            var product = await _context.Products
                .FirstOrDefaultAsync(p =>
                    p.ProductId == model.ProductId &&
                    p.IsActive);

            if (product == null)
            {
                ModelState.AddModelError(
                    "ProductId", "Selected product is not available.");

                await LoadDropdowns(model);
                return View(model);
            }

            if (model.SupplierId.HasValue)
            {
                var supplierExists = await _context.Suppliers.AnyAsync(s =>
                    s.SupplierId == model.SupplierId.Value &&
                    s.IsActive);

                if (!supplierExists)
                {
                    ModelState.AddModelError(
                        "SupplierId", "Selected supplier is not available.");

                    await LoadDropdowns(model);
                    return View(model);
                }
            }

            var suggestion = new ReorderSuggestion
            {
                ProductId = model.ProductId,
                SupplierId = model.SupplierId,
                SuggestedQty = model.SuggestedQty,
                ROP = model.ROP,
                DaysOfStockLeft = model.DaysOfStockLeft,
                Status = ReorderSuggestionStatus.Open,
                GeneratedAt = DateTime.UtcNow
            };

            _context.ReorderSuggestions.Add(suggestion);

            await _context.SaveChangesAsync();

            TempData["Success"] =
                "Reorder suggestion created successfully.";

            return RedirectToAction(nameof(Index));
        }

        // -------------------------------------------------
        // EDIT GET
        // -------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            if (!CanManage)
                return Forbid();

            var suggestion = await _context.ReorderSuggestions
                .FirstOrDefaultAsync(r =>
                    r.ReorderSuggestionId == id);

            if (suggestion == null)
                return NotFound();

            if (suggestion.Status != ReorderSuggestionStatus.Open)
            {
                TempData["Error"] =
                    "Only open suggestions can be edited.";

                return RedirectToAction(nameof(Index));
            }

            var model = new ReorderSuggestionFormViewModel
            {
                ReorderSuggestionId = suggestion.ReorderSuggestionId,
                ProductId = suggestion.ProductId,
                SupplierId = suggestion.SupplierId,
                SuggestedQty = suggestion.SuggestedQty,
                ROP = suggestion.ROP,
                DaysOfStockLeft = suggestion.DaysOfStockLeft,
                Status = suggestion.Status
            };

            await LoadDropdowns(model);

            return View(model);
        }

        // -------------------------------------------------
        // EDIT POST
        // -------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            ReorderSuggestionFormViewModel model)
        {
            if (!CanManage)
                return Forbid();

            if (!ModelState.IsValid)
            {
                await LoadDropdowns(model);
                return View(model);
            }

            var suggestion = await _context.ReorderSuggestions
                .FirstOrDefaultAsync(r =>
                    r.ReorderSuggestionId == model.ReorderSuggestionId);

            if (suggestion == null)
                return NotFound();

            if (suggestion.Status != ReorderSuggestionStatus.Open)
            {
                TempData["Error"] =
                    "Only open suggestions can be edited.";

                return RedirectToAction(nameof(Index));
            }

            var productExists = await _context.Products.AnyAsync(p =>
                p.ProductId == model.ProductId && p.IsActive);

            if (!productExists)
            {
                ModelState.AddModelError(
                    "ProductId", "Selected product is not available.");

                await LoadDropdowns(model);
                return View(model);
            }

            if (model.SupplierId.HasValue)
            {
                var supplierExists = await _context.Suppliers.AnyAsync(s =>
                    s.SupplierId == model.SupplierId.Value &&
                    s.IsActive);

                if (!supplierExists)
                {
                    ModelState.AddModelError(
                        "SupplierId", "Selected supplier is not available.");

                    await LoadDropdowns(model);
                    return View(model);
                }
            }

            suggestion.ProductId = model.ProductId;
            suggestion.SupplierId = model.SupplierId;
            suggestion.SuggestedQty = model.SuggestedQty;
            suggestion.ROP = model.ROP;
            suggestion.DaysOfStockLeft = model.DaysOfStockLeft;

            await _context.SaveChangesAsync();

            TempData["Success"] =
                "Reorder suggestion updated successfully.";

            return RedirectToAction(nameof(Index));
        }


        // Convert an open suggestion into a real draft purchase order.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConvertToPurchaseOrder(int id)
        {
            if (!CanManage)
                return Forbid();

            await using var transaction =
                await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            try
            {
                var suggestion = await _context.ReorderSuggestions
                    .Include(r => r.Product)
                    .FirstOrDefaultAsync(r => r.ReorderSuggestionId == id);

                if (suggestion == null)
                    return NotFound();

                if (suggestion.Status != ReorderSuggestionStatus.Open)
                {
                    TempData["Error"] = "Only open suggestions can be converted.";
                    return RedirectToAction(nameof(Index));
                }

                if (suggestion.SuggestedQty <= 0 ||
                    suggestion.SuggestedQty != decimal.Truncate(suggestion.SuggestedQty))
                {
                    TempData["Error"] = "The suggested quantity must be a positive whole number before creating a purchase order.";
                    return RedirectToAction(nameof(Index));
                }

                if (suggestion.SuggestedQty > int.MaxValue)
                {
                    TempData["Error"] = "The suggested quantity is too large.";
                    return RedirectToAction(nameof(Index));
                }

                var product = await _context.Products
                    .FirstOrDefaultAsync(p => p.ProductId == suggestion.ProductId && p.IsActive);

                if (product == null)
                {
                    TempData["Error"] = "The suggested product is inactive or no longer exists.";
                    return RedirectToAction(nameof(Index));
                }

                var supplierId = suggestion.SupplierId ?? product.PreferredSupplierId;
                if (!supplierId.HasValue)
                {
                    TempData["Error"] = "Assign a supplier to this suggestion or product before converting it.";
                    return RedirectToAction(nameof(Index));
                }

                var supplier = await _context.Suppliers
                    .FirstOrDefaultAsync(s => s.SupplierId == supplierId.Value && s.IsActive);

                if (supplier == null)
                {
                    TempData["Error"] = "The selected supplier is inactive or no longer exists.";
                    return RedirectToAction(nameof(Index));
                }

                if (product.PurchasePrice <= 0)
                {
                    TempData["Error"] = "Set a positive purchase price for this product before creating its purchase order.";
                    return RedirectToAction(nameof(Index));
                }

                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrWhiteSpace(userId))
                    return Unauthorized();

                var quantity = decimal.ToInt32(suggestion.SuggestedQty);
                var purchaseOrder = new PurchaseOrder
                {
                    PoNumber = $"PO-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}",
                    SupplierId = supplier.SupplierId,
                    Status = PurchaseOrderStatus.Draft,
                    OrderDate = DateTime.UtcNow,
                    ExpectedDate = DateOnly.FromDateTime(DateTime.Today.AddDays(Math.Max(0, supplier.LeadTimeDays))),
                    CreatedBy = userId,
                    TotalAmount = suggestion.SuggestedQty * product.PurchasePrice,
                    Items = new List<PurchaseOrderItem>
                    {
                        new PurchaseOrderItem
                        {
                            ProductId = product.ProductId,
                            QtyOrdered = suggestion.SuggestedQty,
                            QtyReceived = 0,
                            UnitCost = product.PurchasePrice
                        }
                    }
                };

                _context.PurchaseOrders.Add(purchaseOrder);
                await _context.SaveChangesAsync();

                suggestion.Status = ReorderSuggestionStatus.Converted;
                _context.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Entity = "ReorderSuggestion",
                    Action = "ConvertToPurchaseOrder",
                    OldValue = "Open",
                    NewValue = $"Converted to draft purchase order {purchaseOrder.PoNumber}",
                    CreatedAt = DateTime.UtcNow
                });

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["Success"] = $"Draft purchase order {purchaseOrder.PoNumber} created. Review and approve it from Purchases.";
                return RedirectToAction("Details", "Purchase", new { id = purchaseOrder.PurchaseOrderId });
            }
            catch (Exception ex) when (ex is DbUpdateException || ex is InvalidOperationException)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = "The purchase order could not be created. " + ex.Message;
                return RedirectToAction(nameof(Index));
            }
        }

        // -------------------------------------------------
        // UPDATE STATUS
        // -------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(
            int id,
            ReorderSuggestionStatus status)
        {
            if (!CanManage)
                return Forbid();

            var suggestion = await _context.ReorderSuggestions
                .FirstOrDefaultAsync(r =>
                    r.ReorderSuggestionId == id);

            if (suggestion == null)
                return NotFound();

            if (suggestion.Status != ReorderSuggestionStatus.Open)
            {
                TempData["Error"] =
                    "This suggestion has already been processed.";

                return RedirectToAction(nameof(Index));
            }

            // Conversion must create a linked PurchaseOrder. This endpoint only dismisses.
            if (status != ReorderSuggestionStatus.Dismissed)
                return BadRequest("Use ConvertToPurchaseOrder to create a draft purchase order.");

            suggestion.Status = status;

            await _context.SaveChangesAsync();

            TempData["Success"] = "Suggestion dismissed successfully.";

            return RedirectToAction(nameof(Index));
        }

        // -------------------------------------------------
        // DELETE
        // -------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            if (!CanManage)
                return Forbid();

            var suggestion = await _context.ReorderSuggestions
                .FirstOrDefaultAsync(r =>
                    r.ReorderSuggestionId == id);

            if (suggestion == null)
                return NotFound();

            if (suggestion.Status != ReorderSuggestionStatus.Open)
            {
                TempData["Error"] =
                    "Only open suggestions can be deleted.";

                return RedirectToAction(nameof(Index));
            }

            _context.ReorderSuggestions.Remove(suggestion);

            await _context.SaveChangesAsync();

            TempData["Success"] =
                "Reorder suggestion deleted successfully.";

            return RedirectToAction(nameof(Index));
        }

        // -------------------------------------------------
        // DROPDOWN HELPER
        // -------------------------------------------------

        private async Task LoadDropdowns(
            ReorderSuggestionFormViewModel model)
        {
            model.Products = await _context.Products
                .Where(p => p.IsActive)
                .OrderBy(p => p.Name)
                .Select(p => new SelectListItem
                {
                    Value = p.ProductId.ToString(),
                    Text = p.Name + " (" + p.SKU + ")"
                })
                .ToListAsync();

            model.Suppliers = await _context.Suppliers
                .Where(s => s.IsActive)
                .OrderBy(s => s.Name)
                .Select(s => new SelectListItem
                {
                    Value = s.SupplierId.ToString(),
                    Text = s.Name
                })
                .ToListAsync();
        }
    }
}
