using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Manager
{
    [Authorize(Roles = "Owner,Manager")]
    public class MReportController : Controller
    {
        [HttpGet]
        public IActionResult Index(string reportType = "sales") =>
            RedirectToAction("Index", "Report", new { reportType });
    }
}
