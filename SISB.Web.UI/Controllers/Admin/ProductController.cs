using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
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
        public async Task<IActionResult> Index(string? search, int? categoryId, bool showInactive = false)
        {
            var allProducts = await _productFacade.GetProductsAsync();
            var products = allProducts.ToList();

            if (!showInactive)
                products = products.Where(p => p.IsActive).ToList();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                products = products.Where(p =>
                    p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    p.SKU.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(p.Barcode) && p.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }

            if (categoryId.HasValue && categoryId.Value > 0)
                products = products.Where(p => p.CategoryId == categoryId.Value).ToList();

            var categories = await _categoryFacade.GetAllAsync();
            var suppliers = await _supplierFacade.GetSuppliersAsync();

            var model = new ProductSupplierCategory
            {
                product = products,
                category = categories,
                supplier = suppliers
            };

            ViewBag.Search = search;
            ViewBag.CategoryId = categoryId;
            ViewBag.ShowInactive = showInactive;
            ViewBag.ActiveProductCount = allProducts.Count(p => p.IsActive);
            ViewBag.NeedAttentions = allProducts.Count(p =>
                p.IsActive && p.StockCount <= p.ReorderLevel);
            ViewBag.Categories = new SelectList(categories, "CategoryId", "Name", categoryId);

            return View(model);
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
            // These values are controlled by stock receiving and the stock ledger.
            ModelState.Remove(nameof(Product.StockCount));
            ModelState.Remove(nameof(Product.WAC));

            if (string.IsNullOrWhiteSpace(product.SKU))
                ModelState.AddModelError(nameof(product.SKU), "SKU is required.");

            if (product.PurchasePrice < 0 || product.SellingPrice < 0 || product.ReorderLevel < 0)
                ModelState.AddModelError("", "Prices and reorder level cannot be negative.");

            await ValidateReferences(product);
            if (!ModelState.IsValid)
            {
                await LoadDropdowns(product.CategoryId, product.PreferredSupplierId);
                return View(product);
            }

            try
            {
                await _productFacade.AddProductAsync(product);
                TempData["Success"] = "Product created successfully. Receive opening stock through a goods receipt.";
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(nameof(product.SKU), ex.Message);
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError("", "The product could not be saved. Check that its SKU and barcode are unique.");
            }

            await LoadDropdowns(product.CategoryId, product.PreferredSupplierId);
            return View(product);
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var product = await _productFacade.GetProductByIdAsync(id);
            if (product == null)
                return NotFound();

            await LoadDropdowns(product.CategoryId, product.PreferredSupplierId);
            return View(product);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Product product)
        {
            if (id != product.ProductId)
                return BadRequest();

            // Inventory totals and WAC are intentionally never accepted from the UI.
            ModelState.Remove(nameof(Product.StockCount));
            ModelState.Remove(nameof(Product.WAC));

            if (product.PurchasePrice < 0 || product.SellingPrice < 0 || product.ReorderLevel < 0)
                ModelState.AddModelError("", "Prices and reorder level cannot be negative.");

            await ValidateReferences(product);
            if (!ModelState.IsValid)
            {
                await LoadDropdowns(product.CategoryId, product.PreferredSupplierId);
                return View(product);
            }

            try
            {
                var updated = await _productFacade.UpdateProductAsync(product);
                if (!updated)
                    return NotFound();

                TempData["Success"] = "Product details updated successfully.";
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(nameof(product.SKU), ex.Message);
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError("", "The product could not be saved. Check that its SKU and barcode are unique.");
            }

            await LoadDropdowns(product.CategoryId, product.PreferredSupplierId);
            return View(product);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Deactivate(int id)
        {
            try
            {
                var updated = await _productFacade.DeleteProductAsync(id);
                if (!updated)
                    return NotFound();

                TempData["Success"] = "Product deactivated. Its transaction history has been preserved.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Error"] = ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        private async Task ValidateReferences(Product product)
        {
            var categories = await _categoryFacade.GetAllAsync();
            if (!categories.Any(c => c.CategoryId == product.CategoryId))
                ModelState.AddModelError(nameof(product.CategoryId), "Select a valid category.");

            if (product.PreferredSupplierId.HasValue)
            {
                var suppliers = await _supplierFacade.GetSuppliersAsync();
                if (!suppliers.Any(s => s.SupplierId == product.PreferredSupplierId.Value && s.IsActive))
                    ModelState.AddModelError(nameof(product.PreferredSupplierId), "Select an active supplier.");
            }
        }

        private async Task LoadDropdowns(int? selectedCategoryId = null, int? selectedSupplierId = null)
        {
            var categories = await _categoryFacade.GetAllAsync();
            var suppliers = (await _supplierFacade.GetSuppliersAsync())
                .Where(s => s.IsActive)
                .OrderBy(s => s.Name)
                .ToList();

            ViewBag.Categories = new SelectList(categories.OrderBy(c => c.Name), "CategoryId", "Name", selectedCategoryId);
            ViewBag.Suppliers = new SelectList(suppliers, "SupplierId", "Name", selectedSupplierId);
        }
    }
}
