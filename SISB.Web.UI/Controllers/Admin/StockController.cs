using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Web.UI.ViewModels.Stock;
using SISB.Framework.Time;
using System.Security.Claims;
using System.Data;

namespace SISB.Web.UI.Controllers.Admin
{
    //[Authorize]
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

        // The SRS allows Sales Staff to enter counts; only Owner/Manager can approve.
        private bool CanManageCounts => User.IsInRole("Sales Staff");

        // ----------------------------------------------------
        // STOCK DASHBOARD
        // ----------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? status,
            string? movementType,
            string? movementSearch,
            string? tab = null,
            int productPage = 1,
            int movementPage = 1,
            int adjustmentPage = 1,
            int countPage = 1)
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

            if (!string.IsNullOrWhiteSpace(movementSearch))
            {
                var term = movementSearch.Trim();
                movementsQuery = movementsQuery.Where(m =>
                    (m.Product != null && m.Product.Name.Contains(term)) ||
                    (m.ReferenceType != null && m.ReferenceType.Contains(term)) ||
                    (m.Reason != null && m.Reason.Contains(term)) ||
                    (m.CreatedByUser != null && m.CreatedByUser.FullName.Contains(term)) ||
                    m.ReferenceId.ToString().Contains(term));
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

            // Sales Staff see only their own adjustment/count/ledger activity.
            if (User.IsInRole("Sales Staff"))
            {
                adjustments = adjustments
                    .Where(a => a.CreatedBy == CurrentUserId)
                    .ToList();
                counts = counts
                    .Where(count => count.StartedBy == CurrentUserId)
                    .ToList();
                movements = movements
                    .Where(m => m.CreatedBy == CurrentUserId)
                    .ToList();
            }

            var allProducts = await _context.Products
                .Where(p => p.IsActive)
                .ToListAsync();

            ViewBag.Search = search;
            ViewBag.StockStatus = status;
            ViewBag.MovementType = movementType;
            ViewBag.MovementSearch = movementSearch;
            ViewBag.ActiveTab = tab;

            const int pageSize = 10;

            var productPages = Math.Max(1, (int)Math.Ceiling(products.Count / (double)pageSize));
            productPage = Math.Clamp(productPage, 1, productPages);

            var movementPages = Math.Max(1, (int)Math.Ceiling(movements.Count / (double)pageSize));
            movementPage = Math.Clamp(movementPage, 1, movementPages);

            var adjustmentPages = Math.Max(1, (int)Math.Ceiling(adjustments.Count / (double)pageSize));
            adjustmentPage = Math.Clamp(adjustmentPage, 1, adjustmentPages);

            var countPages = Math.Max(1, (int)Math.Ceiling(counts.Count / (double)pageSize));
            countPage = Math.Clamp(countPage, 1, countPages);

            ViewBag.ProductPageNumber = productPage;
            ViewBag.ProductTotalPages = productPages;
            ViewBag.ProductTotalItems = products.Count;

            ViewBag.MovementPageNumber = movementPage;
            ViewBag.MovementTotalPages = movementPages;
            ViewBag.MovementTotalItems = movements.Count;

            ViewBag.AdjustmentPageNumber = adjustmentPage;
            ViewBag.AdjustmentTotalPages = adjustmentPages;
            ViewBag.AdjustmentTotalItems = adjustments.Count;

            ViewBag.CountPageNumber = countPage;
            ViewBag.CountTotalPages = countPages;
            ViewBag.CountTotalItems = counts.Count;
            ViewBag.StockPageSize = pageSize;

            var model = new StockIndexViewModel
            {
                Products = products.Skip((productPage - 1) * pageSize).Take(pageSize).ToList(),
                Movements = movements.Skip((movementPage - 1) * pageSize).Take(pageSize).ToList(),
                Adjustments = adjustments.Skip((adjustmentPage - 1) * pageSize).Take(pageSize).ToList(),
                StockCounts = counts.Skip((countPage - 1) * pageSize).Take(pageSize).ToList(),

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
        // CREATE STOCK ADJUSTMENT
        // Sales Staff, Manager and Owner/Admin can submit.
        // ----------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> CreateAdjustment()
        {
            await LoadProducts();
            return View(new StockAdjustmentViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateAdjustment(
            StockAdjustmentViewModel model)
        {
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
            await _context.SaveChangesAsync();

            TempData["Success"] =
                "Stock adjustment submitted for approval.";

            return RedirectToAction(nameof(Index));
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

            return RedirectToAction(nameof(Index));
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

            return RedirectToAction(nameof(Index));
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
                await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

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

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Success"] = "Adjustment approved and stock updated.";

            return RedirectToAction(nameof(Index));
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

            await _context.SaveChangesAsync();

            TempData["Success"] = "Adjustment rejected.";

            return RedirectToAction(nameof(Index));
        }

        // ----------------------------------------------------
        // CREATE STOCK COUNT
        // Sales Staff only: enter physical stock counts.
        // ----------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> CreateCount()
        {
            if (!CanManageCounts)
                return Forbid();

            var products = await _context.Products
                .Where(p => p.IsActive)
                .OrderBy(p => p.Name)
                .Select(p => new { p.ProductId, p.Name })
                .ToListAsync();

            ViewBag.Products = products;
            return View(new StockCountViewModel
            {
                Items = new List<StockCountLineViewModel>
                {
                    new StockCountLineViewModel()
                }
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCount(StockCountViewModel model)
        {
            if (!CanManageCounts)
                return Forbid();

            if (model.Items == null || model.Items.Count != 1)
                ModelState.AddModelError(nameof(model.Items), "Select exactly one product for this physical stock count.");

            var selectedItem = model.Items?.SingleOrDefault();
            if (selectedItem == null || selectedItem.ProductId <= 0)
                ModelState.AddModelError(nameof(model.Items), "Select a product to count.");

            if (selectedItem != null &&
                (selectedItem.CountedQuantity < 0 ||
                 selectedItem.CountedQuantity > 2147483647 ||
                 decimal.Round(selectedItem.CountedQuantity, 3) != selectedItem.CountedQuantity))
            {
                ModelState.AddModelError(nameof(model.Items), "Counted quantity must be between 0 and 2,147,483,647 with up to 3 decimal places.");
            }

            if (!ModelState.IsValid)
            {
                ViewBag.Products = await _context.Products
                    .Where(p => p.IsActive)
                    .OrderBy(p => p.Name)
                    .Select(p => new { p.ProductId, p.Name })
                    .ToListAsync();
                return View(model);
            }

            var product = await _context.Products
                .FirstOrDefaultAsync(p => p.ProductId == selectedItem!.ProductId && p.IsActive);

            if (product == null)
                return BadRequest("The selected product is invalid or inactive.");

            var count = new StockCount
            {
                CountNumber = $"SC-{BangladeshTime.Now:yyyyMMddHHmmss}",
                StartedBy = CurrentUserId,
                StartedAt = DateTime.UtcNow,
                Status = StockCountStatus.Draft,
                Items = new List<StockCountItem>
                {
                    new StockCountItem
                    {
                        ProductId = product.ProductId,
                        SystemQuantity = product.StockCount,
                        CountedQuantity = selectedItem!.CountedQuantity
                    }
                }
            };

            _context.StockCounts.Add(count);
            await _context.SaveChangesAsync();

            TempData["Success"] = "Physical stock count created for the selected product.";
            return RedirectToAction(nameof(Index));
        }

        // ----------------------------------------------------
        // EDIT DRAFT STOCK COUNT
        // ----------------------------------------------------

        [HttpGet]
        public async Task<IActionResult> EditCount(int id, int? productId)
        {
            if (!CanManageCounts)
                return Forbid();

            var count = await _context.StockCounts
                .Include(c => c.Items)
                    .ThenInclude(i => i.Product)
                .FirstOrDefaultAsync(c => c.StockCountId == id);

            if (count == null)
                return NotFound();

            if (count.StartedBy != CurrentUserId)
                return Forbid();

            if (count.Status != StockCountStatus.Draft)
                return BadRequest("Only draft counts can be edited.");

            var selectedItem = productId.HasValue
                ? count.Items.FirstOrDefault(i => i.ProductId == productId.Value)
                : count.Items.OrderBy(i => i.ProductId).FirstOrDefault();

            if (selectedItem == null)
                return NotFound("The selected product is not part of this stock count.");

            ViewBag.CountItems = count.Items
                .OrderBy(i => i.Product.Name)
                .Select(i => new { i.ProductId, ProductName = i.Product.Name })
                .ToList();

            return View(new StockCountViewModel
            {
                StockCountId = count.StockCountId,
                CountNumber = count.CountNumber,
                Items = new List<StockCountLineViewModel>
                {
                    new StockCountLineViewModel
                    {
                        ProductId = selectedItem.ProductId,
                        ProductName = selectedItem.Product.Name,
                        SystemQuantity = selectedItem.SystemQuantity,
                        CountedQuantity = selectedItem.CountedQuantity
                    }
                }
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditCount(StockCountViewModel model)
        {
            if (!CanManageCounts)
                return Forbid();

            var count = await _context.StockCounts
                .Include(c => c.Items)
                .FirstOrDefaultAsync(c => c.StockCountId == model.StockCountId);

            if (count == null)
                return NotFound();

            if (count.StartedBy != CurrentUserId)
                return Forbid();

            if (count.Status != StockCountStatus.Draft)
                return BadRequest("Only draft counts can be edited.");

            if (model.Items == null || model.Items.Count != 1)
                ModelState.AddModelError(nameof(model.Items), "A stock count can update exactly one product.");

            var submittedItem = model.Items?.SingleOrDefault();
            var existingItem = count.Items.SingleOrDefault();

            if (existingItem == null || submittedItem == null ||
                submittedItem.ProductId != existingItem.ProductId)
            {
                ModelState.AddModelError(nameof(model.Items), "The selected product does not match this stock count.");
            }

            if (submittedItem != null &&
                (submittedItem.CountedQuantity < 0 ||
                 submittedItem.CountedQuantity > 2147483647 ||
                 decimal.Round(submittedItem.CountedQuantity, 3) != submittedItem.CountedQuantity))
            {
                ModelState.AddModelError(nameof(model.Items), "Counted quantity must be between 0 and 2,147,483,647 with up to 3 decimal places.");
            }

            if (!ModelState.IsValid)
            {
                var product = existingItem?.ProductId;
                var productName = existingItem == null
                    ? string.Empty
                    : await _context.Products.Where(p => p.ProductId == existingItem.ProductId)
                        .Select(p => p.Name).FirstOrDefaultAsync() ?? string.Empty;

                model.Items = existingItem == null
                    ? new List<StockCountLineViewModel>()
                    : new List<StockCountLineViewModel>
                    {
                        new StockCountLineViewModel
                        {
                            ProductId = existingItem.ProductId,
                            ProductName = productName,
                            SystemQuantity = existingItem.SystemQuantity,
                            CountedQuantity = submittedItem?.CountedQuantity ?? existingItem.CountedQuantity
                        }
                    };
                return View(model);
            }

            existingItem!.CountedQuantity = submittedItem!.CountedQuantity;
            await _context.SaveChangesAsync();

            TempData["Success"] = "Physical count updated for the selected product.";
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

            if (count.StartedBy != CurrentUserId && !CanApprove)
                return Forbid();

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
                await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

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

            if (count.StartedBy != CurrentUserId && !CanApprove)
                return Forbid();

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