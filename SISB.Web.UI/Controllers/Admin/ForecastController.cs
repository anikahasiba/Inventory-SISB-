using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager")]
    public class ForecastController : Controller
    {
        private readonly IForecastResultFacade _forecastFacade;

        public ForecastController(IForecastResultFacade forecastFacade) =>
            _forecastFacade = forecastFacade;

        [HttpGet]
        public async Task<IActionResult> Index(string? search, int? horizon, ForecastMethod? method)
        {
            var allResults = await _forecastFacade.GetForecastResultsAsync();
            var query = allResults.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(x =>
                    (x.Product?.Name?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (x.Product?.SKU?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            if (horizon.HasValue && horizon.Value > 0)
                query = query.Where(x => x.Horizon == horizon.Value);
            if (method.HasValue)
                query = query.Where(x => x.Method == method.Value);

            var results = query.OrderByDescending(x => x.GeneratedAt).ToList();
            ViewBag.Search = search;
            ViewBag.Horizon = horizon;
            ViewBag.Method = method;
            ViewBag.TotalForecasts = allResults.Count;
            ViewBag.LatestGeneratedAt = allResults.OrderByDescending(x => x.GeneratedAt).Select(x => (DateTime?)x.GeneratedAt).FirstOrDefault();
            return View(results);
        }
    }
}