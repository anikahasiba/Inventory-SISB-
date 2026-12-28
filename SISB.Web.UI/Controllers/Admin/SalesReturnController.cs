using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.ViewModels;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager,Sales Staff")]
    public class SalesReturnController : Controller
    {
        private readonly ISaleReturnFacade _returnFacade;
        private readonly ISaleFacade _saleFacade;

        public SalesReturnController(ISaleReturnFacade returnFacade, ISaleFacade saleFacade)
        {
            _returnFacade = returnFacade;
            _saleFacade = saleFacade;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search, string? status, int page = 1)
        {
            var returns = await _returnFacade.GetSaleReturnsAsync();
            if (User.IsInRole("Sales Staff"))
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                returns = returns.Where(r => r.RequestedBy == userId).ToList();
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                returns = returns.Where(r =>
                    r.ReturnNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    r.Sale.InvoiceNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (r.Sale.Customer?.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    r.Reason.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (r.RequestedByUser?.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
                    .ToList();
            }

            if (Enum.TryParse<SaleReturnStatus>(status, true, out var selectedStatus) &&
                Enum.IsDefined(typeof(SaleReturnStatus), selectedStatus))
                returns = returns.Where(r => r.Status == selectedStatus).ToList();

            ViewBag.Search = search;
            ViewBag.SelectedStatus = status;
            ViewBag.ReturnCount = returns.Count;
            ViewBag.PendingCount = returns.Count(r => r.Status == SaleReturnStatus.Pending);
            ViewBag.TotalRefunded = returns.Where(r => r.Status == SaleReturnStatus.Approved).Sum(r => r.TotalAmount);

            const int pageSize = 10;
            var ordered = returns.OrderByDescending(r => r.RequestedAt).ToList();
            var totalPages = Math.Max(1, (int)Math.Ceiling(ordered.Count / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = ordered.Count;
            ViewBag.TotalPages = totalPages;

            return View(ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList());
        }

        [Authorize(Roles = "Sales Staff")]
        [HttpGet]
        public async Task<IActionResult> Create(int saleId)
        {
            var sale = await _saleFacade.GetSaleByIdAsync(saleId);
            if (sale == null) return NotFound();

            var staffId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(staffId)) return Challenge();
            if (sale.CreatedBy != staffId) return Forbid();

            if (sale.Status != SaleStatus.Confirmed && sale.Status != SaleStatus.PartiallyReturned)
                return BadRequest("Only confirmed invoices with returnable items can be requested for return.");

            var reserved = await _returnFacade.GetReservedReturnQuantitiesAsync(saleId);
            var model = BuildCreateModel(sale, reserved);
            if (!model.Items.Any(i => i.RemainingQuantity > 0))
                return BadRequest("All sold quantities have already been returned or reserved by pending requests.");

            return View(model);
        }

        [Authorize(Roles = "Sales Staff")]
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
            if (string.IsNullOrWhiteSpace(userId)) return Challenge();

            var sale = await _saleFacade.GetSaleByIdAsync(model.SaleId);
            if (sale == null) return NotFound();
            if (sale.CreatedBy != userId) return Forbid();
            if (sale.Status != SaleStatus.Confirmed && sale.Status != SaleStatus.PartiallyReturned)
                return BadRequest("This invoice is no longer eligible for a return request.");

            var lines = model.Items.Where(i => i.Quantity > 0).ToList();
            if (lines.Count == 0)
            {
                ModelState.AddModelError("", "Enter a return quantity for at least one item.");
                await ReloadCreateModel(model);
                return View(model);
            }
            if (lines.Any(i => sale.Items.All(s => s.SaleItemId != i.SaleItemId)))
                return BadRequest("A selected item does not belong to this invoice.");

            var request = new SaleReturn
            {
                SaleId = sale.SaleId,
                RequestedBy = userId,
                Reason = model.Reason.Trim(),
                Status = SaleReturnStatus.Pending,
                Items = lines.Select(i => new SaleReturnItem
                {
                    SaleItemId = i.SaleItemId,
                    Quantity = i.Quantity
                }).ToList()
            };

            try
            {
                await _returnFacade.AddSaleReturnAsync(request);
                TempData["Success"] = $"Return request {request.ReturnNo} was sent to the Manager. Stock and invoice balances will change only after approval.";
                return RedirectToAction(nameof(Details), new { id = request.SaleReturnId });
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError("", ex.Message);
                await ReloadCreateModel(model);
                return View(model);
            }
        }

        [Authorize(Roles = "Manager")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Approve(int id)
        {
            var managerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(managerId)) return Challenge();

            try
            {
                await _returnFacade.ApproveSaleReturnAsync(id, managerId);
                TempData["Success"] = "Return request approved. Inventory and invoice balances have been updated.";
            }
            catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }

            return RedirectToAction(nameof(Details), new { id });
        }

        [Authorize(Roles = "Manager")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reject(int id, string rejectionReason)
        {
            var managerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(managerId)) return Challenge();

            try
            {
                await _returnFacade.RejectSaleReturnAsync(id, managerId, rejectionReason);
                TempData["Success"] = "Return request rejected. Inventory and invoice balances were not changed.";
            }
            catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }

            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var request = await _returnFacade.GetSaleReturnByIdAsync(id);
            if (request == null) return NotFound();
            if (User.IsInRole("Sales Staff") &&
                request.RequestedBy != User.FindFirstValue(ClaimTypes.NameIdentifier))
                return Forbid();

            return View(request);
        }

        private static SaleReturnCreateViewModel BuildCreateModel(
            Sale sale, IReadOnlyDictionary<int, decimal> reservedQuantities) =>
            new()
            {
                SaleId = sale.SaleId,
                InvoiceNo = sale.InvoiceNo,
                Items = sale.Items.Select(item =>
                {
                    var reserved = reservedQuantities.GetValueOrDefault(item.SaleItemId);
                    return new SaleReturnLineViewModel
                    {
                        SaleItemId = item.SaleItemId,
                        ProductName = item.Product?.Name ?? $"Product #{item.ProductId}",
                        SKU = item.Product?.SKU ?? "",
                        Unit = item.Product?.Unit ?? "",
                        SoldQuantity = item.Quantity,
                        ReservedQuantity = reserved,
                        RemainingQuantity = Math.Max(0m, item.Quantity - reserved)
                    };
                }).ToList()
            };

        private async Task ReloadCreateModel(SaleReturnCreateViewModel model)
        {
            model.Items ??= new List<SaleReturnLineViewModel>();
            var sale = await _saleFacade.GetSaleByIdAsync(model.SaleId);
            if (sale == null) return;

            var reserved = await _returnFacade.GetReservedReturnQuantitiesAsync(model.SaleId);
            var rebuilt = BuildCreateModel(sale, reserved);
            var submitted = model.Items
                .GroupBy(i => i.SaleItemId)
                .ToDictionary(group => group.Key, group => group.Sum(i => i.Quantity));
            foreach (var line in rebuilt.Items)
                if (submitted.TryGetValue(line.SaleItemId, out var quantity))
                    line.Quantity = Math.Min(Math.Max(0m, quantity), line.RemainingQuantity);

            model.InvoiceNo = rebuilt.InvoiceNo;
            model.Items = rebuilt.Items;
        }
    }
}
