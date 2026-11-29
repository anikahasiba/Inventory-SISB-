using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager")]
    public class ForecastController : Controller
    {
        private readonly ApplicationDbContext _context;

        public ForecastController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search, string? confidence)
        {
            var allForecasts = await _context.ForecastResults
                .AsNoTracking()
                .Include(f => f.Product)
                .Where(f => f.Product.IsActive)
                .OrderByDescending(f => f.GeneratedAt)
                .ThenByDescending(f => f.ForecastResultId)
                .ToListAsync();

            // Keep the latest saved result for each active product.
            var latest = allForecasts
                .GroupBy(f => f.ProductId)
                .Select(g => g.First())
                .OrderBy(f => f.Product.Name)
                .ToList();

            ViewBag.TotalForecasts = latest.Count;
            ViewBag.LowConfidenceCount = latest.Count(f => f.Confidence == ConfidenceLevel.Low);
            ViewBag.MediumConfidenceCount = latest.Count(f => f.Confidence == ConfidenceLevel.Medium);
            ViewBag.HighConfidenceCount = latest.Count(f => f.Confidence == ConfidenceLevel.High);
            ViewBag.LastUpdated = latest.Count == 0 ? null : latest.Max(f => f.GeneratedAt);
            ViewBag.Search = search;
            ViewBag.Confidence = confidence;

            var results = latest.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();
                results = results.Where(f =>
                    f.Product.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    f.Product.SKU.Contains(search, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(confidence) &&
                Enum.TryParse<ConfidenceLevel>(confidence, true, out var level))
            {
                results = results.Where(f => f.Confidence == level);
            }

            return View(results.ToList());
        }
    }
}
