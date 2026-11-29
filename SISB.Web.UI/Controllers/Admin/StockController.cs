using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Web.UI.ViewModels.Stock;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin
{
    //[Authorize]
    [Authorize(Roles = "Owner,Manager,Storekeeper,Sales Staff")]
    public class StockController : Controller
    {
        private readonly ApplicationDbContext _context;

        public StockController(ApplicationDbContext context)
        {
            _context = context;
        }

        private string CurrentUserId =>
            User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        private bool CanApprove =>
            User.IsInRole("Owner") || User.IsInRole("Manager");

        private bool CanManageCounts =>
            User.IsInRole("Owner") ||
            User.IsInRole("Manager") ||
            User.IsInRole("Storekeeper");

        private IActionResult AdjustmentsRedirect() =>
            RedirectToAction(nameof(Index), new { activeTab = "adjustments" });

        // ----------------------------------------------------
        // STOCK DASHBOARD
        // ----------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? status,
            string? movementType,
            string? activeTab = null,
            string? adjustmentSearch = null,
            string? adjustmentStatus = null)
        {
            var productsQuery = _context.Products
                .Where(p => p.IsActive)
                .Include(p => p.Category)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                productsQuery = productsQuery.Where(p =>
                    p.Name.Contains(search) ||
                    p.SKU.Contains(search) ||
                    (p.Barcode != null && p.Barcode.Contains(search)));
            }

            if (status == "Low")
                productsQuery = productsQuery.Where(p =>
                    p.StockCount > 0 && p.StockCount <= p.ReorderLevel);

            if (status == "Out")
                productsQuery = productsQuery.Where(p => p.StockCount <= 0);

            if (status == "Healthy")
                productsQuery = productsQuery.Where(p =>
                    p.StockCount > p.ReorderLevel);

            var movementsQuery = _context.StockMovements
                .Include(m => m.Product)
                .Include(m => m.CreatedByUser)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(movementType) &&
                Enum.TryParse<StockMovementType>(movementType, true, out var type))
            {
                movementsQuery = movementsQuery.Where(m => m.Type == type);
            }

            if (!string.IsNullOrWhiteSpace(search))
                movementsQuery = movementsQuery.Where(m =>
                    m.Product.Name.Contains(search) || m.Product.SKU.Contains(search));

            ViewBag.Search = search;
            ViewBag.Status = status;
            ViewBag.MovementType = movementType;
            ViewBag.ActiveTab = activeTab switch
            {
                "ledger" => "ledger",
                "adjustments" => "adjustments",
                "counts" => "counts",
                _ => "levels"
            };

            var products = await productsQuery
                .AsNoTracking()
                .OrderBy(p => p.Name)
                .ToListAsync();

            var adjustmentsQuery = _context.StockAdjustments
                .AsNoTracking()
                .Include(a => a.Product)
                .Include(a => a.CreatedByUser)
                .Include(a => a.ApprovedByUser)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(adjustmentSearch))
            {
                var term = adjustmentSearch.Trim();
                adjustmentsQuery = adjustmentsQuery.Where(a =>
                    a.Product.Name.Contains(term) ||
                    a.Product.SKU.Contains(term) ||
                    a.Reason.Contains(term) ||
                    a.CreatedByUser.FullName.Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(adjustmentStatus) &&
                Enum.TryParse<StockAdjustmentStatus>(adjustmentStatus, true, out var parsedAdjustmentStatus))
            {
                adjustmentsQuery = adjustmentsQuery.Where(a => a.Status == parsedAdjustmentStatus);
            }

            var adjustments = await adjustmentsQuery
                .OrderByDescending(a => a.CreatedAt)
                .ToListAsync();

            ViewBag.AdjustmentSearch = adjustmentSearch;
            ViewBag.AdjustmentStatus = adjustmentStatus;

            var counts = await _context.StockCounts
                .Include(c => c.StartedByUser)
                .Include(c => c.ApprovedByUser)
                .Include(c => c.Items)
                    .ThenInclude(i => i.Product)
                .OrderByDescending(c => c.StartedAt)
                .ToListAsync();

            var movements = await movementsQuery
                .OrderByDescending(m => m.CreatedAt)
                .Take(200)
                .ToListAsync();

            var allProducts = await _context.Products
                .AsNoTracking()
                .Where(p => p.IsActive)
                .ToListAsync();

            var model = new StockIndexViewModel
            {
                Products = products,
                Movements = movements,
                Adjustments = adjustments,
                StockCounts = counts,

                TotalStockValue = allProducts.Sum(p =>
                    p.StockCount * p.WAC),

                LowStockCount = allProducts.Count(p =>
                    p.StockCount > 0 && p.StockCount <= p.ReorderLevel),

                OutOfStockCount = allProducts.Count(p =>
                    p.StockCount <= 0),

                PendingAdjustmentCount = await _context.StockAdjustments.CountAsync(a =>
                    a.Status == StockAdjustmentStatus.Pending),

                PendingCountCount = counts.Count(c =>
                    c.Status == StockCountStatus.Submitted),

                CanApprove = CanApprove,
                CanManageCounts = CanManageCounts,
                CurrentUserId = CurrentUserId
            };

            return View(model);
        }

        // ----------------------------------------------------
        // CREATE STOCK ADJUSTMENT
        // Sales Staff, Manager and Owner/Admin can submit.
        // ----------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> CreateAdjustment()
        {
            await LoadProducts();
            return View(new StockAdjustmentViewModel
            {
                Direction = "Decrease",
                Quantity = 1
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateAdjustment(
            StockAdjustmentViewModel model)
        {
            if (model.Direction != "Increase" && model.Direction != "Decrease")
                ModelState.AddModelError(nameof(model.Direction), "Select Increase or Decrease.");

            if (string.IsNullOrWhiteSpace(CurrentUserId))
                return Unauthorized("Please sign in again before submitting an adjustment.");

            if (!ModelState.IsValid)
            {
                await LoadProducts();
                return View(model);
            }

            var product = await _context.Products
                .FirstOrDefaultAsync(p => p.ProductId == model.ProductId && p.IsActive);

            if (product == null)
            {
                ModelState.AddModelError("ProductId", "Active product not found.");
                await LoadProducts();
                return View(model);
            }

            if (model.Quantity != decimal.Truncate(model.Quantity))
            {
                ModelState.AddModelError(
                    "Quantity",
                    "This product currently uses whole-number stock quantities.");

                await LoadProducts();
                return View(model);
            }

            decimal signedQuantity =
                model.Direction == "Increase"
                    ? model.Quantity
                    : -model.Quantity;

            if (signedQuantity > int.MaxValue ||
                signedQuantity < -int.MaxValue ||
                product.StockCount + signedQuantity > int.MaxValue ||
                product.StockCount + signedQuantity < 0)
            {
                ModelState.AddModelError(
                    "Quantity",
                    "The adjustment must keep stock between zero and the maximum supported quantity.");

                await LoadProducts(model.ProductId);
                return View(model);
            }

            var adjustment = new StockAdjustment
            {
                ProductId = model.ProductId,
                Quantity = signedQuantity,
                Reason = model.Reason.Trim(),
                CreatedBy = CurrentUserId,
                CreatedAt = DateTime.UtcNow,
                Status = StockAdjustmentStatus.Pending
            };

            _context.StockAdjustments.Add(adjustment);
            await _context.SaveChangesAsync();

            TempData["Success"] =
                "Stock adjustment submitted for approval.";

            return AdjustmentsRedirect();
        }

        // ----------------------------------------------------
        // EDIT PENDING STOCK ADJUSTMENT
        // ----------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> EditAdjustment(int id)
        {
            var adjustment = await _context.StockAdjustments
                .FirstOrDefaultAsync(a => a.StockAdjustmentId == id);

            if (adjustment == null)
                return NotFound();

            if (adjustment.Status != StockAdjustmentStatus.Pending)
                return BadRequest("Only pending adjustments can be edited.");

            if (adjustment.CreatedBy != CurrentUserId && !CanApprove)
                return Forbid();

            await LoadProducts(adjustment.ProductId);

            return View(new StockAdjustmentViewModel
            {
                StockAdjustmentId = adjustment.StockAdjustmentId,
                ProductId = adjustment.ProductId,
                Quantity = Math.Abs(adjustment.Quantity),
                Direction = adjustment.Quantity >= 0 ? "Increase" : "Decrease",
                Reason = adjustment.Reason
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditAdjustment(
            StockAdjustmentViewModel model)
        {
            if (model.Direction != "Increase" && model.Direction != "Decrease")
                ModelState.AddModelError(nameof(model.Direction), "Select Increase or Decrease.");

            if (!ModelState.IsValid)
            {
                await LoadProducts(model.ProductId);
                return View(model);
            }

            var adjustment = await _context.StockAdjustments
                .FirstOrDefaultAsync(a =>
                    a.StockAdjustmentId == model.StockAdjustmentId);

            if (adjustment == null)
                return NotFound();

            if (adjustment.Status != StockAdjustmentStatus.Pending)
                return BadRequest("Only pending adjustments can be edited.");

            if (adjustment.CreatedBy != CurrentUserId && !CanApprove)
                return Forbid();

            if (model.Quantity != decimal.Truncate(model.Quantity))
            {
                ModelState.AddModelError(
                    "Quantity",
                    "Quantity must be a whole number.");

                await LoadProducts(model.ProductId);
                return View(model);
            }

            var product = await _context.Products
                .FirstOrDefaultAsync(p => p.ProductId == model.ProductId && p.IsActive);

            if (product == null)
            {
                ModelState.AddModelError("ProductId", "Select an active product.");
                await LoadProducts(model.ProductId);
                return View(model);
            }

            var signedQuantity = model.Direction == "Increase"
                ? model.Quantity
                : -model.Quantity;

            if (product.StockCount + signedQuantity > int.MaxValue ||
                product.StockCount + signedQuantity < 0)
            {
                ModelState.AddModelError(
                    "Quantity",
                    "The adjustment must keep stock between zero and the maximum supported quantity.");

                await LoadProducts(model.ProductId);
                return View(model);
            }

            adjustment.ProductId = model.ProductId;
            adjustment.Quantity = signedQuantity;
            adjustment.Reason = model.Reason.Trim();

            await _context.SaveChangesAsync();

            TempData["Success"] = "Adjustment updated successfully.";

            return AdjustmentsRedirect();
        }

        // ----------------------------------------------------
        // DELETE PENDING ADJUSTMENT
        // ----------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAdjustment(int id)
        {
            var adjustment = await _context.StockAdjustments
                .FirstOrDefaultAsync(a => a.StockAdjustmentId == id);

            if (adjustment == null)
                return NotFound();

            if (adjustment.Status != StockAdjustmentStatus.Pending)
                return BadRequest("Only pending adjustments can be deleted.");

            if (adjustment.CreatedBy != CurrentUserId && !CanApprove)
                return Forbid();

            _context.StockAdjustments.Remove(adjustment);
            await _context.SaveChangesAsync();

            TempData["Success"] = "Adjustment deleted.";

            return AdjustmentsRedirect();
        }

        // ----------------------------------------------------
        // APPROVE ADJUSTMENT
        // Manager / Owner / Admin only.
        // ----------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveAdjustment(int id)
        {
            if (!CanApprove)
                return Forbid();

            await using var transaction =
                await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            var adjustment = await _context.StockAdjustments
                .FirstOrDefaultAsync(a => a.StockAdjustmentId == id);

            if (adjustment == null)
                return NotFound();

            if (adjustment.Status != StockAdjustmentStatus.Pending)
            {
                TempData["Error"] = "This adjustment has already been processed.";
                return AdjustmentsRedirect();
            }

            if (adjustment.CreatedBy == CurrentUserId)
                return Forbid();

            var product = await _context.Products
                .FirstOrDefaultAsync(p => p.ProductId == adjustment.ProductId);

            if (product == null || !product.IsActive)
            {
                TempData["Error"] = "This product is inactive or no longer exists. The pending adjustment was not applied.";
                return AdjustmentsRedirect();
            }

            if (adjustment.Quantity != decimal.Truncate(adjustment.Quantity) ||
                product.StockCount + adjustment.Quantity < 0 ||
                product.StockCount + adjustment.Quantity > int.MaxValue)
            {
                TempData["Error"] = "The current stock balance no longer supports this adjustment. Edit the request or submit a new one.";
                return AdjustmentsRedirect();
            }

            product.StockCount = checked(product.StockCount + (int)adjustment.Quantity);

            adjustment.Status = StockAdjustmentStatus.Approved;
            adjustment.ApprovedBy = CurrentUserId;
            adjustment.ApprovedAt = DateTime.UtcNow;

            _context.StockMovements.Add(new StockMovement
            {
                ProductId = product.ProductId,
                Type = StockMovementType.Adjustment,
                Quantity = adjustment.Quantity,
                ReferenceType = "StockAdjustment",
                ReferenceId = adjustment.StockAdjustmentId,
                Reason = adjustment.Reason,
                CreatedBy = CurrentUserId,
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Success"] = "Adjustment approved and stock updated.";

            return AdjustmentsRedirect();
        }

        // ----------------------------------------------------
        // REJECT ADJUSTMENT
        // ----------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectAdjustment(int id)
        {
            if (!CanApprove)
                return Forbid();

            var adjustment = await _context.StockAdjustments
                .FirstOrDefaultAsync(a => a.StockAdjustmentId == id);

            if (adjustment == null)
                return NotFound();

            if (adjustment.Status != StockAdjustmentStatus.Pending)
                return BadRequest("This adjustment has already been processed.");

            if (adjustment.CreatedBy == CurrentUserId)
                return Forbid();

            adjustment.Status = StockAdjustmentStatus.Rejected;
            adjustment.ApprovedBy = CurrentUserId;
            adjustment.ApprovedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            TempData["Success"] = "Adjustment rejected.";

            return AdjustmentsRedirect();
        }

        // ----------------------------------------------------
        // CREATE STOCK COUNT
        // Manager / Owner / Admin only.
        // ----------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> CreateCount()
        {
            if (!CanManageCounts)
                return Forbid();

            var products = await _context.Products
                .Where(p => p.IsActive)
                .OrderBy(p => p.Name)
                .ToListAsync();

            var model = new StockCountViewModel
            {
                Items = products.Select(p => new StockCountLineViewModel
                {
                    ProductId = p.ProductId,
                    ProductName = p.Name,
                    SystemQuantity = p.StockCount,
                    CountedQuantity = p.StockCount
                }).ToList()
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCount(StockCountViewModel model)
        {
            if (!CanManageCounts)
                return Forbid();

            if (model.Items == null || model.Items.Count == 0)
                ModelState.AddModelError(nameof(model.Items), "Add at least one product to the count.");

            if (!ModelState.IsValid)
                return View(model);

            var productIds = model.Items.Select(i => i.ProductId).ToList();

            var products = await _context.Products
                .Where(p => productIds.Contains(p.ProductId) && p.IsActive)
                .ToListAsync();

            if (products.Count != productIds.Distinct().Count() ||
                productIds.Count != productIds.Distinct().Count())
                return BadRequest("One or more products are invalid or duplicated.");

            if (model.Items.Any(i => i.CountedQuantity < 0 ||
                i.CountedQuantity != decimal.Truncate(i.CountedQuantity)))
                return BadRequest("Counted quantities must be non-negative whole numbers.");

            var count = new StockCount
            {
                CountNumber = $"SC-{DateTime.UtcNow:yyyyMMddHHmmss}",
                StartedBy = CurrentUserId,
                StartedAt = DateTime.UtcNow,
                Status = StockCountStatus.Draft,
                Items = model.Items.Select(item =>
                {
                    var product = products.First(p =>
                        p.ProductId == item.ProductId);

                    return new StockCountItem
                    {
                        ProductId = product.ProductId,
                        SystemQuantity = product.StockCount,
                        CountedQuantity = item.CountedQuantity
                    };
                }).ToList()
            };

            _context.StockCounts.Add(count);
            await _context.SaveChangesAsync();

            TempData["Success"] = "Stock count created.";

            return RedirectToAction(nameof(Index));
        }

        // ----------------------------------------------------
        // EDIT DRAFT STOCK COUNT
        // ----------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> EditCount(int id)
        {
            if (!CanManageCounts)
                return Forbid();

            var count = await _context.StockCounts
                .Include(c => c.Items)
                    .ThenInclude(i => i.Product)
                .FirstOrDefaultAsync(c => c.StockCountId == id);

            if (count == null)
                return NotFound();

            if (count.Status != StockCountStatus.Draft)
                return BadRequest("Only draft counts can be edited.");

            return View(new StockCountViewModel
            {
                StockCountId = count.StockCountId,
                CountNumber = count.CountNumber,
                Items = count.Items.Select(i => new StockCountLineViewModel
                {
                    ProductId = i.ProductId,
                    ProductName = i.Product.Name,
                    SystemQuantity = i.SystemQuantity,
                    CountedQuantity = i.CountedQuantity
                }).ToList()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditCount(StockCountViewModel model)
        {
            if (!CanManageCounts)
                return Forbid();

            if (!ModelState.IsValid)
                return View(model);

            var count = await _context.StockCounts
                .Include(c => c.Items)
                .FirstOrDefaultAsync(c => c.StockCountId == model.StockCountId);

            if (count == null)
                return NotFound();

            if (count.Status != StockCountStatus.Draft)
                return BadRequest("Only draft counts can be edited.");

            if (model.Items == null ||
                model.Items.Count != count.Items.Count ||
                model.Items.Select(i => i.ProductId).Distinct().Count() != model.Items.Count ||
                model.Items.Any(i => !count.Items.Any(existing => existing.ProductId == i.ProductId)))
                return BadRequest("The submitted stock-count lines do not match this count.");

            if (model.Items.Any(i => i.CountedQuantity < 0 ||
                i.CountedQuantity != decimal.Truncate(i.CountedQuantity)))
                return BadRequest("Counted quantities must be non-negative whole numbers.");

            foreach (var item in model.Items)
            {
                var existing = count.Items.First(i => i.ProductId == item.ProductId);
                existing.CountedQuantity = item.CountedQuantity;
            }

            await _context.SaveChangesAsync();

            TempData["Success"] = "Stock count updated.";

            return RedirectToAction(nameof(Index));
        }

        // ----------------------------------------------------
        // SUBMIT STOCK COUNT FOR APPROVAL
        // ----------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitCount(int id)
        {
            if (!CanManageCounts)
                return Forbid();

            var count = await _context.StockCounts
                .FirstOrDefaultAsync(c => c.StockCountId == id);

            if (count == null)
                return NotFound();

            if (count.Status != StockCountStatus.Draft)
                return BadRequest("Only draft counts can be submitted.");

            count.Status = StockCountStatus.Submitted;

            await _context.SaveChangesAsync();

            TempData["Success"] = "Stock count submitted for approval.";

            return RedirectToAction(nameof(Index));
        }

        // ----------------------------------------------------
        // APPROVE STOCK COUNT
        // ----------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveCount(int id)
        {
            if (!CanApprove)
                return Forbid();

            await using var transaction =
                await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            var count = await _context.StockCounts
                .Include(c => c.Items)
                .FirstOrDefaultAsync(c => c.StockCountId == id);

            if (count == null)
                return NotFound();

            if (count.Status != StockCountStatus.Submitted)
                return BadRequest("Only submitted counts can be approved.");

            foreach (var item in count.Items)
            {
                if (item.CountedQuantity != decimal.Truncate(item.CountedQuantity))
                    return BadRequest("Product stock must use whole-number quantities.");

                var product = await _context.Products
                    .FirstOrDefaultAsync(p => p.ProductId == item.ProductId);

                if (product == null)
                    return BadRequest("A product in this count no longer exists.");

                var variance = item.CountedQuantity - product.StockCount;

                if (variance != 0)
                {
                    product.StockCount = (int)item.CountedQuantity;

                    _context.StockMovements.Add(new StockMovement
                    {
                        ProductId = product.ProductId,
                        Type = StockMovementType.Adjustment,
                        Quantity = variance,
                        ReferenceType = "StockCount",
                        ReferenceId = count.StockCountId,
                        Reason = $"Stock count {count.CountNumber}",
                        CreatedBy = CurrentUserId,
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }

            count.Status = StockCountStatus.Approved;
            count.ApprovedBy = CurrentUserId;
            count.ApprovedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Success"] = "Stock count approved and stock updated.";

            return RedirectToAction(nameof(Index));
        }

        // ----------------------------------------------------
        // REJECT STOCK COUNT
        // ----------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectCount(int id)
        {
            if (!CanApprove)
                return Forbid();

            var count = await _context.StockCounts
                .FirstOrDefaultAsync(c => c.StockCountId == id);

            if (count == null)
                return NotFound();

            if (count.Status != StockCountStatus.Submitted)
                return BadRequest("Only submitted counts can be rejected.");

            count.Status = StockCountStatus.Rejected;
            count.ApprovedBy = CurrentUserId;
            count.ApprovedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            TempData["Success"] = "Stock count rejected.";

            return RedirectToAction(nameof(Index));
        }

        // ----------------------------------------------------
        // DELETE DRAFT STOCK COUNT
        // ----------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteCount(int id)
        {
            if (!CanManageCounts)
                return Forbid();

            var count = await _context.StockCounts
                .Include(c => c.Items)
                .FirstOrDefaultAsync(c => c.StockCountId == id);

            if (count == null)
                return NotFound();

            if (count.Status != StockCountStatus.Draft)
                return BadRequest("Only draft counts can be deleted.");

            _context.StockCounts.Remove(count);
            await _context.SaveChangesAsync();

            TempData["Success"] = "Stock count deleted.";

            return RedirectToAction(nameof(Index));
        }

        // ----------------------------------------------------
        // HELPERS
        // ----------------------------------------------------

        private async Task LoadProducts(int? selectedProductId = null)
        {
            var productsQuery = _context.Products
                .Where(p => p.IsActive || (selectedProductId.HasValue && p.ProductId == selectedProductId.Value));

            ViewBag.Products = await productsQuery
                .OrderBy(p => p.Name)
                .ToListAsync();
        }
    }
}