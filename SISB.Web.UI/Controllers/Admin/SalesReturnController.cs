using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.ViewModels;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager")]
    public class SalesReturnController : Controller
    {
        private readonly ISaleReturnFacade _returnFacade;
        private readonly ISaleFacade _saleFacade;

        public SalesReturnController(
            ISaleReturnFacade returnFacade,
            ISaleFacade saleFacade)
        {
            _returnFacade = returnFacade;
            _saleFacade = saleFacade;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search, int page = 1)
        {
            var returns = await _returnFacade.GetSaleReturnsAsync();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                returns = returns.Where(r =>
                    r.ReturnNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    r.Sale.InvoiceNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (r.Sale.Customer?.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
                    .ToList();
            }

            ViewBag.Search = search;
            ViewBag.ReturnCount = returns.Count;
            ViewBag.TotalRefunded = returns.Sum(r => r.TotalAmount);

            const int pageSize = 10;
            var orderedReturns = returns.OrderByDescending(r => r.ReturnDate).ToList();
            var totalPages = Math.Max(1, (int)Math.Ceiling(orderedReturns.Count / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);

            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = orderedReturns.Count;
            ViewBag.TotalPages = totalPages;

            return View(orderedReturns
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList());
        }

        // Return posting immediately updates stock and invoice balances, so only Managers may approve it.
        [Authorize(Roles = "Manager")]
        [HttpGet]
        public async Task<IActionResult> Create(int saleId)
        {
            var sale = await _saleFacade.GetSaleByIdAsync(saleId);
            if (sale == null) return NotFound();

            if (sale.Status != SaleStatus.Confirmed &&
                sale.Status != SaleStatus.PartiallyReturned)
                return BadRequest("Only confirmed invoices with returnable items can be returned.");

            var returnedQuantities = await _returnFacade.GetReturnedQuantitiesAsync(saleId);
            var model = BuildCreateModel(sale, returnedQuantities);

            if (!model.Items.Any(i => i.RemainingQuantity > 0))
                return BadRequest("All items on this invoice have already been returned.");

            return View(model);
        }

        [Authorize(Roles = "Manager")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(SaleReturnCreateViewModel model)
        {
            if (!ModelState.IsValid)
            {
                await ReloadCreateModel(model);
                return View(model);
            }

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var sale = await _saleFacade.GetSaleByIdAsync(model.SaleId);
            if (sale == null) return NotFound();

            if (sale.Status != SaleStatus.Confirmed &&
                sale.Status != SaleStatus.PartiallyReturned)
                return BadRequest("This invoice is no longer eligible for a return.");

            var requestedLines = model.Items.Where(i => i.Quantity > 0).ToList();
            if (requestedLines.Count == 0)
            {
                ModelState.AddModelError("", "Enter a return quantity for at least one item.");
                await ReloadCreateModel(model);
                return View(model);
            }

            if (requestedLines.Any(i => sale.Items.All(s => s.SaleItemId != i.SaleItemId)))
                return BadRequest("A selected item does not belong to this invoice.");

            var saleReturn = new SaleReturn
            {
                SaleId = sale.SaleId,
                ProcessedBy = userId,
                Reason = model.Reason.Trim(),
                Items = requestedLines.Select(i => new SaleReturnItem
                {
                    SaleItemId = i.SaleItemId,
                    Quantity = i.Quantity
                }).ToList()
            };

            try
            {
                await _returnFacade.AddSaleReturnAsync(saleReturn);
                TempData["Success"] = $"Return {saleReturn.ReturnNo} processed. Inventory and invoice balances were updated.";
                return RedirectToAction(nameof(Details), new { id = saleReturn.SaleReturnId });
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError("", ex.Message);
                await ReloadCreateModel(model);
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var saleReturn = await _returnFacade.GetSaleReturnByIdAsync(id);
            return saleReturn == null ? NotFound() : View(saleReturn);
        }

        private static SaleReturnCreateViewModel BuildCreateModel(
            Sale sale,
            IReadOnlyDictionary<int, decimal> returnedQuantities)
        {
            return new SaleReturnCreateViewModel
            {
                SaleId = sale.SaleId,
                InvoiceNo = sale.InvoiceNo,
                Items = sale.Items.Select(item =>
                {
                    var previouslyReturned = returnedQuantities.GetValueOrDefault(item.SaleItemId);
                    return new SaleReturnLineViewModel
                    {
                        SaleItemId = item.SaleItemId,
                        ProductName = item.Product?.Name ?? $"Product #{item.ProductId}",
                        SKU = item.Product?.SKU ?? "",
                        Unit = item.Product?.Unit ?? "",
                        SoldQuantity = item.Quantity,
                        PreviouslyReturnedQuantity = previouslyReturned,
                        RemainingQuantity = Math.Max(0m, item.Quantity - previouslyReturned),
                        Quantity = 0m
                    };
                }).ToList()
            };
        }

        private async Task ReloadCreateModel(SaleReturnCreateViewModel model)
        {
            var sale = await _saleFacade.GetSaleByIdAsync(model.SaleId);
            if (sale == null) return;

            var returned = await _returnFacade.GetReturnedQuantitiesAsync(model.SaleId);
            var rebuilt = BuildCreateModel(sale, returned);
            var submitted = model.Items.ToDictionary(i => i.SaleItemId, i => i.Quantity);

            foreach (var line in rebuilt.Items)
                if (submitted.TryGetValue(line.SaleItemId, out var quantity))
                    line.Quantity = Math.Min(Math.Max(0m, quantity), line.RemainingQuantity);

            model.InvoiceNo = rebuilt.InvoiceNo;
            model.Items = rebuilt.Items;
        }
    }
}
