using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Manager
{
    [Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager")]
    public class MForecastController : Controller
    {
        [HttpGet]
        public IActionResult Index()
        {
            // Avoid the legacy static manager forecast prototype. Both roles use
            // the same database-backed Smart Reorder workflow.
            return RedirectToAction("Index", "Reorder");
        }
    }
}
