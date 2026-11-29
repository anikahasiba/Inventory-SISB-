using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Web.UI.ViewModels.Stock;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager,Sales Staff")]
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

        private bool CanManageCounts => CanApprove;

        private bool CanSubmitAdjustment =>
            User.IsInRole("Sales Staff") || User.IsInRole("Manager") ||
            User.IsInRole("Owner");

        // ----------------------------------------------------
        // STOCK DASHBOARD
        // ----------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? status,
            string? movementType)
        {
            var productsQuery = _context.Products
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

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                movementsQuery = movementsQuery.Where(m =>
                    m.Product.Name.Contains(term) || m.Product.SKU.Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(movementType) &&
                Enum.TryParse<StockMovementType>(movementType, true, out var type))
            {
                movementsQuery = movementsQuery.Where(m => m.Type == type);
            }

            var products = await productsQuery
                .OrderBy(p => p.Name)
                .ToListAsync();

            var adjustments = await _context.StockAdjustments
                .Include(a => a.Product)
                .Include(a => a.CreatedByUser)
                .Include(a => a.ApprovedByUser)
                .OrderByDescending(a => a.CreatedAt)
                .ToListAsync();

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

                PendingAdjustmentCount = adjustments.Count(a =>
                    a.Status == StockAdjustmentStatus.Pending),

                PendingCountCount = counts.Count(c =>
                    c.Status == StockCountStatus.Submitted),

                CanApprove = CanApprove,
                CanManageCounts = CanManageCounts
            };

            return View(model);
        }

        // ----------------------------------------------------
        // LIST STOCK ADJUSTMENTS
        // ----------------------------------------------------
        [HttpGet]
        public async Task<IActionResult> Adjustments(string? search, string? status)
        {
            var query = _context.StockAdjustments.AsNoTracking()
                .Include(a => a.Product)
                .Include(a => a.CreatedByUser)
                .Include(a => a.ApprovedByUser)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(a => a.Product.Name.Contains(term) ||
                    a.Product.SKU.Contains(term) || a.Reason.Contains(term) ||
                    a.CreatedByUser.FullName.Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.TryParse<StockAdjustmentStatus>(status, true, out var parsed))
                    return BadRequest("Invalid adjustment status.");
                query = query.Where(a => a.Status == parsed);
            }

            var model = await query.OrderByDescending(a => a.CreatedAt).ToListAsync();
            ViewBag.TotalCount = await _context.StockAdjustments.CountAsync();
            ViewBag.PendingCount = await _context.StockAdjustments.CountAsync(a => a.Status == StockAdjustmentStatus.Pending);
            ViewBag.ApprovedCount = await _context.StockAdjustments.CountAsync(a => a.Status == StockAdjustmentStatus.Approved);
            ViewBag.RejectedCount = await _context.StockAdjustments.CountAsync(a => a.Status == StockAdjustmentStatus.Rejected);
            ViewBag.Search = search;
            ViewBag.Status = status;
            ViewBag.CanApprove = CanApprove;
            return View(model);
        }

        // CREATE STOCK ADJUSTMENT
        // Sales Staff, Manager and Owner/Admin can submit.
        // ----------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> CreateAdjustment()
        {
            if (!CanSubmitAdjustment) return Forbid();
            await LoadProducts();
            return View(new StockAdjustmentViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateAdjustment(
            StockAdjustmentViewModel model)
        {
            if (!CanSubmitAdjustment) return Forbid();
            if (!ModelState.IsValid)
            {
                await LoadProducts();
                return View(model);
            }

            var product = await _context.Products
                .FirstOrDefaultAsync(p => p.ProductId == model.ProductId && p.IsActive);

            if (product == null)
            {
                ModelState.AddModelError("ProductId", "Product not found.");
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

            if (model.Direction != "Increase" && model.Direction != "Decrease")
            {
                ModelState.AddModelError(nameof(model.Direction), "Select a valid adjustment direction.");
                await LoadProducts();
                return View(model);
            }

            decimal signedQuantity =
                model.Direction == "Increase"
                    ? model.Quantity
                    : -model.Quantity;

            if (product.StockCount + signedQuantity < 0)
            {
                ModelState.AddModelError(
                    "Quantity",
                    "The adjustment cannot make stock negative.");

                await LoadProducts();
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
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = CurrentUserId,
                Entity = "StockAdjustment",
                Action = "Create",
                NewValue = $"ProductId={adjustment.ProductId}; Quantity={adjustment.Quantity}; Reason={adjustment.Reason}",
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            TempData["Success"] =
                "Stock adjustment submitted for approval.";

            return RedirectToAction(nameof(Adjustments));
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

            await LoadProducts();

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
            if (!ModelState.IsValid)
            {
                await LoadProducts();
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

                await LoadProducts();
                return View(model);
            }

            var product = await _context.Products
                .FirstOrDefaultAsync(p => p.ProductId == model.ProductId && p.IsActive);

            if (product == null)
            {
                ModelState.AddModelError("ProductId", "Product not found.");
                await LoadProducts();
                return View(model);
            }

            if (model.Direction != "Increase" && model.Direction != "Decrease")
            {
                ModelState.AddModelError(nameof(model.Direction), "Select a valid adjustment direction.");
                await LoadProducts();
                return View(model);
            }

            var signedQuantity = model.Direction == "Increase"
                ? model.Quantity
                : -model.Quantity;

            if (product.StockCount + signedQuantity < 0)
            {
                ModelState.AddModelError(
                    "Quantity",
                    "The adjustment cannot make stock negative.");

                await LoadProducts();
                return View(model);
            }

            adjustment.ProductId = model.ProductId;
            adjustment.Quantity = signedQuantity;
            adjustment.Reason = model.Reason.Trim();

            await _context.SaveChangesAsync();

            TempData["Success"] = "Adjustment updated successfully.";

            return RedirectToAction(nameof(Adjustments));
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

            return RedirectToAction(nameof(Adjustments));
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
                return BadRequest("This adjustment has already been processed.");

            var product = await _context.Products
                .FirstOrDefaultAsync(p => p.ProductId == adjustment.ProductId);

            if (product == null)
                return NotFound("Product not found.");

            if (adjustment.Quantity != decimal.Truncate(adjustment.Quantity))
                return BadRequest("Stock quantity must be a whole number.");

            if (product.StockCount + adjustment.Quantity < 0)
                return BadRequest("Insufficient stock for this adjustment.");

            product.StockCount += (int)adjustment.Quantity;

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

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = CurrentUserId,
                Entity = "StockAdjustment",
                Action = "Approve",
                NewValue = $"StockAdjustmentId={adjustment.StockAdjustmentId}; ProductId={product.ProductId}; Quantity={adjustment.Quantity}; Reason={adjustment.Reason}",
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Success"] = "Adjustment approved and stock updated.";

            return RedirectToAction(nameof(Adjustments));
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

            adjustment.Status = StockAdjustmentStatus.Rejected;
            adjustment.ApprovedBy = CurrentUserId;
            adjustment.ApprovedAt = DateTime.UtcNow;

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = CurrentUserId,
                Entity = "StockAdjustment",
                Action = "Reject",
                NewValue = $"StockAdjustmentId={adjustment.StockAdjustmentId}; ProductId={adjustment.ProductId}; Quantity={adjustment.Quantity}; Reason={adjustment.Reason}",
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            TempData["Success"] = "Adjustment rejected.";

            return RedirectToAction(nameof(Adjustments));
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

            if (!ModelState.IsValid)
                return View(model);

            var productIds = model.Items.Select(i => i.ProductId).ToList();

            var products = await _context.Products
                .Where(p => productIds.Contains(p.ProductId) && p.IsActive)
                .ToListAsync();

            if (products.Count != productIds.Distinct().Count())
                return BadRequest("One or more products are invalid.");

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

            foreach (var item in model.Items)
            {
                var existing = count.Items.FirstOrDefault(i =>
                    i.ProductId == item.ProductId);

                if (existing == null)
                    continue;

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
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = CurrentUserId,
                Entity = "StockCount",
                Action = "Submit",
                NewValue = $"StockCountId={count.StockCountId}; CountNumber={count.CountNumber}; Items={count.Items.Count}",
                CreatedAt = DateTime.UtcNow
            });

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
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = CurrentUserId,
                Entity = "StockCount",
                Action = "Approve",
                NewValue = $"StockCountId={count.StockCountId}; CountNumber={count.CountNumber}; ItemCount={count.Items.Count}",
                CreatedAt = DateTime.UtcNow
            });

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
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = CurrentUserId,
                Entity = "StockCount",
                Action = "Reject",
                NewValue = $"StockCountId={count.StockCountId}; CountNumber={count.CountNumber}",
                CreatedAt = DateTime.UtcNow
            });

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

        private async Task LoadProducts()
        {
            ViewBag.Products = await _context.Products
                .Where(p => p.IsActive)
                .OrderBy(p => p.Name)
                .ToListAsync();
        }
    }
}