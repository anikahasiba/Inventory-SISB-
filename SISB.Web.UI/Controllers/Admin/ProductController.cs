using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.Models;

namespace SISB.Web.UI.Controllers
{
    [Authorize(Roles = "Owner,Manager")]
    public class ProductController : Controller
    {
        private readonly IAuditLogFacade _auditLogFacade;
        private readonly IProductFacade _productFacade;
        private readonly IAuditLogFacade _auditLogFacade;
        private readonly ICategoryFacade _categoryFacade;
        private readonly IAuditLogFacade _auditLogFacade;
        private readonly ISupplierFacade _supplierFacade;

        public ProductController(IProductFacade productFacade, ICategoryFacade categoryFacade, ISupplierFacade supplierFacade, IAuditLogFacade auditLogFacade)
        {
            _productFacade = productFacade;
            _categoryFacade = categoryFacade;
            _supplierFacade = supplierFacade;
            _auditLogFacade = auditLogFacade;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search, int? categoryId, bool showInactive = false)
        {
            var products = await _productFacade.GetProductsAsync();
            var categories = await _categoryFacade.GetAllAsync();
            var suppliers = await _supplierFacade.GetSuppliersAsync();

            var activeProducts = products.Where(p => p.IsActive).ToList();
            ViewBag.ActiveProductCount = activeProducts.Count;
            ViewBag.InactiveProductCount = products.Count - activeProducts.Count;
            ViewBag.NeedAttentions = activeProducts.Count(p => p.StockCount <= p.ReorderLevel);
            ViewBag.Search = search;
            ViewBag.CategoryId = categoryId;
            ViewBag.ShowInactive = showInactive;

            if (!showInactive) products = products.Where(p => p.IsActive).ToList();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                products = products.Where(p =>
                    p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    p.SKU.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(p.Barcode) && p.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();
            }
            if (categoryId.HasValue && categoryId.Value > 0)
                products = products.Where(p => p.CategoryId == categoryId.Value).ToList();

            ViewBag.Categories = new SelectList(categories, "CategoryId", "Name", categoryId);
            return View(new ProductSupplierCategory { product = products, supplier = suppliers, category = categories });
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadDropdowns();
            return View(new Product { IsActive = true, StockCount = 0, WAC = 0 });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Product product)
        {
            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(product);
            }

            var category = await _categoryFacade.GetByIdAsync(product.CategoryId);
            if (category == null)
            {
                ModelState.AddModelError(nameof(product.CategoryId), "Select a valid category.");
                await LoadDropdowns();
                return View(product);
            }

            if (product.PreferredSupplierId.HasValue)
            {
                var supplier = await _supplierFacade.GetSupplierByIdAsync(product.PreferredSupplierId.Value);
                if (supplier == null || !supplier.IsActive)
                {
                    ModelState.AddModelError(nameof(product.PreferredSupplierId), "Select an active supplier.");
                    await LoadDropdowns();
                    return View(product);
                }
            }

            product.SKU = product.SKU.Trim();
            if (await _productFacade.IsSkuExistsAsync(product.SKU))
            {
                ModelState.AddModelError(nameof(product.SKU), "This SKU is already in use.");
                await LoadDropdowns();
                return View(product);
            }

            product.Name = product.Name.Trim();
            product.IsActive = true;
            product.StockCount = 0;
            product.WAC = 0;
            await _productFacade.AddProductAsync(product);
            await WriteAuditAsync("Create", null, $"ProductId={product.ProductId}; SKU={product.SKU}; Name={product.Name}; CategoryId={product.CategoryId}");

            TempData["SuccessMessage"] = "Product created. Initial stock must be entered through a goods receipt or approved stock adjustment.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var product = await _productFacade.GetProductByIdAsync(id);
            if (product == null) return NotFound();
            await LoadDropdowns();
            return View(product);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Product product)
        {
            if (id != product.ProductId) return BadRequest();
            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(product);
            }

            var existing = await _productFacade.GetProductByIdAsync(id);
            if (existing == null) return NotFound();

            if (await _categoryFacade.GetByIdAsync(product.CategoryId) == null)
            {
                ModelState.AddModelError(nameof(product.CategoryId), "Select a valid category.");
                await LoadDropdowns();
                return View(product);
            }

            if (product.PreferredSupplierId.HasValue)
            {
                var supplier = await _supplierFacade.GetSupplierByIdAsync(product.PreferredSupplierId.Value);
                if (supplier == null || !supplier.IsActive)
                {
                    ModelState.AddModelError(nameof(product.PreferredSupplierId), "Select an active supplier.");
                    await LoadDropdowns();
                    return View(product);
                }
            }

            product.SKU = product.SKU.Trim();
            if (!string.Equals(existing.SKU, product.SKU, StringComparison.OrdinalIgnoreCase) &&
                await _productFacade.IsSkuExistsAsync(product.SKU))
            {
                ModelState.AddModelError(nameof(product.SKU), "This SKU is already in use.");
                await LoadDropdowns();
                return View(product);
            }

            var oldValue = $"SKU={existing.SKU}; Name={existing.Name}; CategoryId={existing.CategoryId}; SellingPrice={existing.SellingPrice:N2}; ReorderLevel={existing.ReorderLevel}";
            if (!await _productFacade.UpdateProductAsync(product)) return NotFound();
            await WriteAuditAsync("Update", oldValue, $"SKU={product.SKU}; Name={product.Name}; CategoryId={product.CategoryId}; SellingPrice={product.SellingPrice:N2}; ReorderLevel={product.ReorderLevel}");
            TempData["SuccessMessage"] = "Product details updated. Stock and weighted average cost were preserved.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(int id, bool isActive)
        {
            var product = await _productFacade.GetProductByIdAsync(id);
            if (product == null) return NotFound();

            var previousState = product.IsActive;
            if (isActive)
            {
                product.IsActive = true;
                if (!await _productFacade.UpdateProductAsync(product)) return NotFound();
            }
            else
            {
                if (!await _productFacade.DeleteProductAsync(id)) return NotFound();
            }
            await WriteAuditAsync(isActive ? "Activate" : "Deactivate", $"IsActive={previousState}", $"IsActive={isActive}; ProductId={id}; SKU={product.SKU}");

            TempData["SuccessMessage"] = isActive ? "Product reactivated." : "Product deactivated. Historical records were retained.";
            return RedirectToAction(nameof(Index), new { showInactive = !isActive });
        }

        private async Task LoadDropdowns()
        {
            var categories = await _categoryFacade.GetAllAsync();
            var suppliers = (await _supplierFacade.GetSuppliersAsync()).Where(s => s.IsActive).OrderBy(s => s.Name).ToList();
            ViewBag.Categories = new SelectList(categories, "CategoryId", "Name");
            ViewBag.Suppliers = new SelectList(suppliers, "SupplierId", "Name");
        }

        private Task WriteAuditAsync(string action, string? oldValue, string? newValue)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Task.CompletedTask;

            return _auditLogFacade.AddAuditLogAsync(new AuditLog
            {
                UserId = userId,
                Entity = "Product",
                Action = action,
                OldValue = oldValue,
                NewValue = newValue,
                CreatedAt = DateTime.UtcNow
            });
        }

    }
}