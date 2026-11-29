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
            if (from.HasValue)
                query = query.Where(x => x.CreatedAt >= from.Value.Date.ToUniversalTime());
            if (to.HasValue)
                query = query.Where(x => x.CreatedAt < to.Value.Date.AddDays(1).ToUniversalTime());

            var model = query.OrderByDescending(x => x.CreatedAt).ToList();
            ViewBag.Search = search;
            ViewBag.Entity = entity;
            ViewBag.Action = action;
            ViewBag.From = from?.ToString("yyyy-MM-dd");
            ViewBag.To = to?.ToString("yyyy-MM-dd");
            ViewBag.TotalEntries = allLogs.Count;
            ViewBag.TodayEntries = allLogs.Count(x => x.CreatedAt.Date == DateTime.UtcNow.Date);
            ViewBag.EntityOptions = allLogs.Select(x => x.Entity).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x => x).ToList();
            return View(model);
        }
    }
}