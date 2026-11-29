
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Web.UI.ViewModels.Reorder;

namespace SISB.Web.UI.Controllers.Admin
{
    //[Authorize]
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
            User.IsInRole("Manager") ||
            User.IsInRole("Admin");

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
                .Include(r => r.PurchaseOrder)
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

            if (status != ReorderSuggestionStatus.Dismissed)
                return BadRequest("Create a purchase order to convert a reorder suggestion.");

            suggestion.Status = status;

            await _context.SaveChangesAsync();

            TempData["Success"] = "Reorder suggestion dismissed successfully.";

            return RedirectToAction(nameof(Index));
        }

        // -------------------------------------------------
        // CREATE A LINKED PURCHASE ORDER FROM A REORDER SUGGESTION
        // -------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreatePurchaseOrder(int id)
        {
            if (!CanManage)
                return Forbid();

            var userId = User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized();

            await using var transaction = await _context.Database
                .BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            var suggestion = await _context.ReorderSuggestions
                .Include(r => r.Product)
                .Include(r => r.Supplier)
                .Include(r => r.PurchaseOrder)
                .FirstOrDefaultAsync(r => r.ReorderSuggestionId == id);

            if (suggestion == null)
                return NotFound();

            if (suggestion.Status != ReorderSuggestionStatus.Open)
            {
                TempData["Error"] = "Only open reorder suggestions can create a purchase order.";
                return RedirectToAction(nameof(Index));
            }

            if (suggestion.Supplier == null || !suggestion.Supplier.IsActive)
            {
                TempData["Error"] = "Assign an active supplier before creating a purchase order.";
                return RedirectToAction(nameof(Edit), new { id });
            }

            if (!suggestion.Product.IsActive || suggestion.SuggestedQty <= 0)
            {
                TempData["Error"] = "The suggested product or quantity is no longer valid.";
                return RedirectToAction(nameof(Index));
            }

            var quantity = decimal.Ceiling(suggestion.SuggestedQty);
            var unitCost = suggestion.Product.PurchasePrice > 0
                ? suggestion.Product.PurchasePrice
                : suggestion.Product.WAC;

            if (unitCost <= 0)
            {
                TempData["Error"] = "Set a valid purchase price for this product before creating its order.";
                return RedirectToAction(nameof(Index));
            }

            var purchaseOrder = new PurchaseOrder
            {
                PoNumber = $"PO-AI-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..35],
                SupplierId = suggestion.SupplierId.Value,
                CreatedBy = userId,
                OrderDate = DateTime.UtcNow,
                ExpectedDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(
                    Math.Max(0, suggestion.Supplier.LeadTimeDays))),
                Status = PurchaseOrderStatus.Draft,
                Items = new List<PurchaseOrderItem>
                {
                    new()
                    {
                        ProductId = suggestion.ProductId,
                        QtyOrdered = quantity,
                        QtyReceived = 0,
                        UnitCost = unitCost
                    }
                }
            };

            purchaseOrder.TotalAmount = quantity * unitCost;
            _context.PurchaseOrders.Add(purchaseOrder);
            suggestion.Status = ReorderSuggestionStatus.Converted;
            suggestion.PurchaseOrder = purchaseOrder;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Success"] = $"Draft purchase order {purchaseOrder.PoNumber} created from this suggestion.";
            return RedirectToAction("Details", "Purchase", new { id = purchaseOrder.PurchaseOrderId });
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
