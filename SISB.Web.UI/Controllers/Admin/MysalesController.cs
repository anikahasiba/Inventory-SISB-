using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Facade.Interface;
using System.Security.Claims;
using SISB.Framework.Time;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Sales Staff")]
    public class MysalesController : Controller
    {
        private readonly ISaleFacade _saleFacade;

        public MysalesController(ISaleFacade saleFacade) => _saleFacade = saleFacade;

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search, string? paymentMethod, string? status,
            DateTime? fromDate, DateTime? toDate, int page = 1)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Challenge();

            var sales = (await _saleFacade.GetSalesAsync())
                .Where(s => s.CreatedBy == userId)
                .OrderByDescending(s => s.SaleDate)
                .ToList();

            var today = BangladeshTime.Today;
            ViewBag.TodayTotal = sales.Where(s => BangladeshTime.ToBangladesh(s.SaleDate).Date == today && s.Status != SISB.Entities.SaleStatus.Voided)
                .Sum(s => s.Total);
            ViewBag.TodayInvoices = sales.Count(s => BangladeshTime.ToBangladesh(s.SaleDate).Date == today && s.Status != SISB.Entities.SaleStatus.Voided);
            ViewBag.TodayDue = sales.Where(s => BangladeshTime.ToBangladesh(s.SaleDate).Date == today && s.Status != SISB.Entities.SaleStatus.Voided)
                .Sum(s => Math.Max(0m, s.Total - s.PaidAmount));

            string? dateError = null;
            if (fromDate.HasValue && fromDate.Value.Date > today)
                dateError = "The From date cannot be in the future.";
            else if (toDate.HasValue && toDate.Value.Date > today)
                dateError = "The To date cannot be in the future.";
            else if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
                dateError = "The From date cannot be after the To date.";

            ViewBag.DateError = dateError;
            if (dateError != null)
            {
                fromDate = null;
                toDate = null;
            }

            if (fromDate.HasValue)
                sales = sales.Where(s => BangladeshTime.ToBangladesh(s.SaleDate).Date >= fromDate.Value.Date).ToList();
            if (toDate.HasValue)
                sales = sales.Where(s => BangladeshTime.ToBangladesh(s.SaleDate).Date <= toDate.Value.Date).ToList();
            if (!string.IsNullOrWhiteSpace(paymentMethod))
                sales = sales.Where(s => s.PaymentMethod.ToString().Equals(paymentMethod, StringComparison.OrdinalIgnoreCase)).ToList();
            if (!string.IsNullOrWhiteSpace(status))
                sales = sales.Where(s => s.Status.ToString().Equals(status, StringComparison.OrdinalIgnoreCase)).ToList();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                sales = sales.Where(s =>
                    s.InvoiceNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (s.Customer != null && s.Customer.Name.Contains(term, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }

            ViewBag.Search = search;
            ViewBag.PaymentMethod = paymentMethod;
            ViewBag.Status = status;
            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");

            const int pageSize = 10;
            var totalPages = Math.Max(1, (int)Math.Ceiling(sales.Count / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);

            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = sales.Count;
            ViewBag.TotalPages = totalPages;

            return View(sales
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList());
        }
    }
}
