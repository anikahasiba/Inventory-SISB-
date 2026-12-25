using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Admin
{
    [Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager")]
    public class ForecastController : Controller
    {
        [HttpGet]
        public IActionResult Index()
        {
            // The former Forecast view was a static prototype with sample products
            // and a client-side-only "create" confirmation. Route users to the
            // database-backed Smart Reorder workflow instead.
            return RedirectToAction("Index", "Reorder");
        }
    }
}
