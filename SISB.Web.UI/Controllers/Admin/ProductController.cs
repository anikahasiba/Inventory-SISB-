using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.Models;

namespace SISB.Web.UI.Controllers
{
    [Authorize(Roles = "Owner,Manager")]
    public class ProductController : Controller
    {
        private readonly IProductFacade _productFacade;
        private readonly ICategoryFacade _categoryFacade;
        private readonly ISupplierFacade _supplierFacade;

        public ProductController(
            IProductFacade productFacade,
            ICategoryFacade categoryFacade,
            ISupplierFacade supplierFacade)
        {
            _productFacade = productFacade;
            _categoryFacade = categoryFacade;
            _supplierFacade = supplierFacade;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search, string? stockStatus, bool includeInactive = false)
        {
            var products = await _productFacade.GetProductsAsync();
            var all = products.ToList();

            ViewBag.ActiveProductCount = all.Count(p => p.IsActive);
            ViewBag.NeedAttentions = all.Count(p => p.IsActive && p.StockCount <= p.ReorderLevel);
            ViewBag.IncludeInactive = includeInactive;
            ViewBag.Search = search;
            ViewBag.StockStatus = stockStatus;

            if (!includeInactive)
                products = products.Where(p => p.IsActive).ToList();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                products = products.Where(p =>
                    p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    p.SKU.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (p.Barcode != null && p.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }

            if (stockStatus == "Out")
                products = products.Where(p => p.StockCount <= 0).ToList();
            else if (stockStatus == "Low")
                products = products.Where(p => p.StockCount > 0 && p.StockCount <= p.ReorderLevel).ToList();
            else if (stockStatus == "Healthy")
                products = products.Where(p => p.StockCount > p.ReorderLevel).ToList();

            var categories = await _categoryFacade.GetAllAsync();
            var suppliers = await _supplierFacade.GetSuppliersAsync();

            return View(new ProductSupplierCategory
            {
                product = products,
                supplier = suppliers,
                category = categories
            });
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadDropdowns();
            return View(new Product());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Product product)
        {
            // SKU can be omitted and generated server-side as required by FR-PRD-02.
            ModelState.Remove(nameof(product.SKU));
            if (string.IsNullOrWhiteSpace(product.SKU))
                product.SKU = $"SKU-{Guid.NewGuid():N}"[..16].ToUpperInvariant();

            product.SKU = product.SKU.Trim();
            if (await _productFacade.IsSkuExistsAsync(product.SKU))
                ModelState.AddModelError(nameof(product.SKU), "SKU already exists.");

            var categories = await _categoryFacade.GetAllAsync();
            if (!categories.Any(c => c.CategoryId == product.CategoryId))
                ModelState.AddModelError(nameof(product.CategoryId), "Select a valid category.");

            if (product.PreferredSupplierId.HasValue)
            {
                var supplier = await _supplierFacade.GetSupplierByIdAsync(product.PreferredSupplierId.Value);
                if (supplier == null || !supplier.IsActive)
                    ModelState.AddModelError(nameof(product.PreferredSupplierId), "Select an active supplier.");
            }

            if (product.PurchasePrice < 0 || product.SellingPrice < 0 || product.ReorderLevel < 0)
                ModelState.AddModelError("", "Prices and reorder level cannot be negative.");

            //if (!ModelState.IsValid)
            //{
            //    await LoadDropdowns();
            //    return View(product);
            //}

            product.IsActive = true;
            product.StockCount = 0;
            product.WAC = 0m;
            await _productFacade.AddProductAsync(product);
            TempData["SuccessMessage"] = "Product added successfully.";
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
            if (id != product.ProductId)
                return BadRequest();

            var existing = await _productFacade.GetProductByIdAsync(id);
            if (existing == null)
                return NotFound();

            product.SKU = product.SKU?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(product.SKU))
            {
                ModelState.AddModelError(nameof(product.SKU), "SKU is required.");
            }
            else if (!string.Equals(
                         existing.SKU,
                         product.SKU,
                         StringComparison.OrdinalIgnoreCase) &&
                     await _productFacade.IsSkuExistsAsync(product.SKU))
            {
                ModelState.AddModelError(
                    nameof(product.SKU),
                    $"The SKU '{product.SKU}' is already assigned to another product.");
            }

            var categories = await _categoryFacade.GetAllAsync();
            if (!categories.Any(c => c.CategoryId == product.CategoryId))
                ModelState.AddModelError(nameof(product.CategoryId), "Select a valid category.");

            if (product.PreferredSupplierId.HasValue)
            {
                var supplier = await _supplierFacade.GetSupplierByIdAsync(product.PreferredSupplierId.Value);
                if (supplier == null || !supplier.IsActive)
                    ModelState.AddModelError(nameof(product.PreferredSupplierId), "Select an active supplier.");
            }

            if (product.PurchasePrice < 0 || product.SellingPrice < 0 || product.ReorderLevel < 0)
                ModelState.AddModelError("", "Prices and reorder level cannot be negative.");

            // Do not call the database update when validation has failed.
            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(product);
            }

            try
            {
                if (!await _productFacade.UpdateProductAsync(product))
                    return NotFound();

                TempData["SuccessMessage"] = "Product updated successfully.";
                return RedirectToAction(nameof(Index));
            }
            catch (DbUpdateException ex) when (IsDuplicateKeyException(ex))
            {
                var model = new ErrorViewModel
                {
                    Title = "Product SKU already exists",
                    Message = $"The SKU '{product.SKU}' is already assigned to another product. Choose a different SKU and try again.",
                    ErrorCode = "SKU_DUPLICATE",
                    RequestId = HttpContext.TraceIdentifier,
                    ReturnUrl = Url.Action(nameof(Index), "Product") ?? "/Product/Index"
                };

                Response.StatusCode = StatusCodes.Status409Conflict;
                return View("~/Views/Shared/Error.cshtml", model);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(int id, bool isActive)
        {
            var updated = await _productFacade.SetProductActiveAsync(id, isActive);
            if (!updated) return NotFound();
            TempData["SuccessMessage"] = isActive ? "Product reactivated." : "Product deactivated.";

            return RedirectToAction(nameof(Index), new { includeInactive = true });
        }

        private static bool IsDuplicateKeyException(Exception exception)
        {
            for (Exception? current = exception; current != null; current = current.InnerException)
            {
                if (current is SqlException sqlException &&
                    (sqlException.Number == 2601 || sqlException.Number == 2627))
                {
                    return true;
                }
            }

            return false;
        }

        private async Task LoadDropdowns()
        {
            var categories = await _categoryFacade.GetAllAsync();
            var suppliers = await _supplierFacade.GetSuppliersAsync();

            ViewBag.Categories = new SelectList(categories, "CategoryId", "Name");
            ViewBag.Suppliers = new SelectList(
                suppliers.Where(s => s.IsActive), "SupplierId", "Name");
        }
    }
}
