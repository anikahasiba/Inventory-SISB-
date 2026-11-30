using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Facade.Interface;
using System.Security.Claims;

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
            DateTime? fromDate, DateTime? toDate)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Challenge();

            var sales = (await _saleFacade.GetSalesAsync())
                .Where(s => s.CreatedBy == userId)
                .OrderByDescending(s => s.SaleDate)
                .ToList();

            var today = DateTime.Today;
            ViewBag.TodayTotal = sales.Where(s => s.SaleDate.Date == today && s.Status != SISB.Entities.SaleStatus.Voided)
                .Sum(s => s.Total);
            ViewBag.TodayInvoices = sales.Count(s => s.SaleDate.Date == today && s.Status != SISB.Entities.SaleStatus.Voided);
            ViewBag.TodayDue = sales.Where(s => s.SaleDate.Date == today && s.Status != SISB.Entities.SaleStatus.Voided)
                .Sum(s => Math.Max(0m, s.Total - s.PaidAmount));

            if (fromDate.HasValue)
                sales = sales.Where(s => s.SaleDate.Date >= fromDate.Value.Date).ToList();
            if (toDate.HasValue)
                sales = sales.Where(s => s.SaleDate.Date <= toDate.Value.Date).ToList();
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
            return View(sales);
        }
    }
}
