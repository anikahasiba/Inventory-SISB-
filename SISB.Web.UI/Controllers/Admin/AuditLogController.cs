using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner")]
    public class AuditLogController : Controller
    {
        private static readonly TimeSpan BangladeshOffset = TimeSpan.FromHours(6);
        private readonly ApplicationDbContext _context;

        public AuditLogController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search, string? actionName,
            DateTime? fromDate, DateTime? toDate)
        {
            var all = _context.AuditLogs
                .AsNoTracking()
                .Include(a => a.User);

            ViewBag.TodayChanges = await all.CountAsync(a =>
                a.CreatedAt >= DateTime.UtcNow.Add(BangladeshOffset).Date.Subtract(BangladeshOffset) &&
                a.CreatedAt < DateTime.UtcNow.Add(BangladeshOffset).Date.AddDays(1).Subtract(BangladeshOffset));

            ViewBag.WeekChanges = await all.CountAsync(a =>
                a.CreatedAt >= DateTime.UtcNow.Add(BangladeshOffset).Date.AddDays(-6).Subtract(BangladeshOffset));

            ViewBag.Search = search;
            ViewBag.ActionName = actionName;
            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");

            var query = all.AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(a =>
                    a.Entity.Contains(term) ||
                    a.Action.Contains(term) ||
                    a.User.FullName.Contains(term) ||
                    (a.User.Email != null && a.User.Email.Contains(term)));
            }

            if (!string.IsNullOrWhiteSpace(actionName))
                query = query.Where(a => a.Action == actionName);

            if (fromDate.HasValue)
            {
                var fromUtc = DateTime.SpecifyKind(
                    fromDate.Value.Date.Subtract(BangladeshOffset), DateTimeKind.Utc);
                query = query.Where(a => a.CreatedAt >= fromUtc);
            }

            if (toDate.HasValue)
            {
                var endUtc = DateTime.SpecifyKind(
                    toDate.Value.Date.AddDays(1).Subtract(BangladeshOffset), DateTimeKind.Utc);
                query = query.Where(a => a.CreatedAt < endUtc);
            }

            ViewBag.ActionOptions = await _context.AuditLogs.AsNoTracking()
                .Select(a => a.Action).Distinct().OrderBy(a => a).ToListAsync();

            var entries = await query
                .OrderByDescending(a => a.CreatedAt)
                .Take(500)
                .ToListAsync();

            ViewBag.TotalMatching = await query.CountAsync();
            return View(entries);
        }
    }
}