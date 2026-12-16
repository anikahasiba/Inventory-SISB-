using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Manager
{
    [Authorize(Roles = "Owner,Manager")]
    public class MDashboardController : Controller
    {
        [HttpGet]
        public IActionResult Index(string period = "30days") =>
            RedirectToAction("Index", "Dashboard", new { period });
    }
}
