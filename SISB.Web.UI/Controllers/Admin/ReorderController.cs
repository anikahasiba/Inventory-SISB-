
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
            string? status,
            int page = 1)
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

            const int pageSize = 10;
            var filteredCount = await query.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(filteredCount / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);

            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = filteredCount;
            ViewBag.TotalPages = totalPages;

            var model = new ReorderIndexViewModel
            {
                Suggestions = await query
                    .OrderBy(r => r.Status)
                    .ThenBy(r => r.DaysOfStockLeft)
                    .ThenByDescending(r => r.GeneratedAt)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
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

            if (status != ReorderSuggestionStatus.Dismissed &&
                status != ReorderSuggestionStatus.Converted)
            {
                return BadRequest("Invalid status.");
            }

            suggestion.Status = status;

            await _context.SaveChangesAsync();

            TempData["Success"] =
                status == ReorderSuggestionStatus.Converted
                    ? "Suggestion marked as converted."
                    : "Suggestion dismissed successfully.";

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
