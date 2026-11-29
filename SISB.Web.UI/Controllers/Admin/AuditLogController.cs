using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Facade.Interface;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner")]
    public class AuditLogController : Controller
    {
        private readonly IAuditLogFacade _auditLogFacade;

        public AuditLogController(IAuditLogFacade auditLogFacade) =>
            _auditLogFacade = auditLogFacade;

        [HttpGet]
        public async Task<IActionResult> Index(string? search, string? entity, string? action, DateTime? from, DateTime? to)
        {
            var allLogs = await _auditLogFacade.GetAuditLogsAsync();
            var query = allLogs.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(x =>
                    x.Entity.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Action.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (x.User?.FullName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (x.User?.Email?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (x.OldValue?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (x.NewValue?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            if (!string.IsNullOrWhiteSpace(entity))
                query = query.Where(x => x.Entity.Equals(entity, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(action))
                query = query.Where(x => x.Action.Equals(action, StringComparison.OrdinalIgnoreCase));
            // The date filters are entered in Bangladesh local time (UTC+6), while audit timestamps are stored in UTC.
            if (from.HasValue)
            {
                var fromUtc = DateTime.SpecifyKind(from.Value.Date.AddHours(-6), DateTimeKind.Utc);
                query = query.Where(x => x.CreatedAt >= fromUtc);
            }
            if (to.HasValue)
            {
                var toUtcExclusive = DateTime.SpecifyKind(to.Value.Date.AddDays(1).AddHours(-6), DateTimeKind.Utc);
                query = query.Where(x => x.CreatedAt < toUtcExclusive);
            }

            var model = query.OrderByDescending(x => x.CreatedAt).ToList();
            ViewBag.Search = search;
            ViewBag.Entity = entity;
            ViewBag.Action = action;
            ViewBag.From = from?.ToString("yyyy-MM-dd");
            ViewBag.To = to?.ToString("yyyy-MM-dd");
            ViewBag.TotalEntries = allLogs.Count;
            var todayDhaka = DateTime.UtcNow.AddHours(6).Date;
            var todayStartUtc = DateTime.SpecifyKind(todayDhaka.AddHours(-6), DateTimeKind.Utc);
            var tomorrowStartUtc = todayStartUtc.AddDays(1);
            ViewBag.TodayEntries = allLogs.Count(x => x.CreatedAt >= todayStartUtc && x.CreatedAt < tomorrowStartUtc);
            ViewBag.EntityOptions = allLogs.Select(x => x.Entity).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x => x).ToList();
            return View(model);
        }
    }
}