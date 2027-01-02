using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Framework.Time;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner")]
    public class AuditLogController : Controller
    {
        private readonly IAuditLogFacade _auditLogFacade;

        public AuditLogController(IAuditLogFacade auditLogFacade) =>
            _auditLogFacade = auditLogFacade;

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? actionName,
            string? entity,
            DateTime? fromDate,
            DateTime? toDate,
            int page = 1)
        {
            const int pageSize = 50;
            page = Math.Max(1, page);

            var all = await _auditLogFacade.GetAuditLogsAsync();
            var today = BangladeshTime.Today.Date;
            string? dateError = null;

            if (fromDate.HasValue && fromDate.Value.Date > today)
                dateError = "From date cannot be in the future.";
            else if (toDate.HasValue && toDate.Value.Date > today)
                dateError = "To date cannot be in the future.";
            else if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
                dateError = "From date cannot be after To date.";

            ViewBag.DateError = dateError;
            if (dateError != null)
            {
                fromDate = null;
                toDate = null;
            }

            var query = all.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(x =>
                    x.Entity.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Action.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (x.User?.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (x.OldValue?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (x.NewValue?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            if (!string.IsNullOrWhiteSpace(actionName))
                query = query.Where(x => x.Action.Equals(actionName, StringComparison.OrdinalIgnoreCase));

            if (!string.IsNullOrWhiteSpace(entity))
                query = query.Where(x => x.Entity.Equals(entity, StringComparison.OrdinalIgnoreCase));

            if (fromDate.HasValue)
                query = query.Where(x => BangladeshTime.ToBangladesh(x.CreatedAt).Date >= fromDate.Value.Date);

            if (toDate.HasValue)
                query = query.Where(x => BangladeshTime.ToBangladesh(x.CreatedAt).Date <= toDate.Value.Date);

            var filtered = query.OrderByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.AuditLogId)
                .ToList();

            ViewBag.TotalEntries = all.Count;
            ViewBag.FilteredEntries = filtered.Count;
            ViewBag.TodayCount = all.Count(x => BangladeshTime.ToBangladesh(x.CreatedAt).Date == BangladeshTime.Today);
            ViewBag.DeleteCount = filtered.Count(x => x.Action.Equals("Delete", StringComparison.OrdinalIgnoreCase));
            ViewBag.Search = search;
            ViewBag.ActionName = actionName;
            ViewBag.Entity = entity;
            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");
            ViewBag.Actions = all.Select(x => x.Action).Distinct().OrderBy(x => x).ToList();
            ViewBag.Entities = all.Select(x => x.Entity).Distinct().OrderBy(x => x).ToList();
            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.PageCount = Math.Max(1, (int)Math.Ceiling(filtered.Count / (double)pageSize));

            return View(filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList());
        }
    }
}
