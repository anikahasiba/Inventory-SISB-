using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Manager
{
    [Authorize(Roles = "Owner,Manager")]
    public class MForecast : Controller
    {
        public IActionResult Index()
        {
            return RedirectToAction("Index", "Forecast");
        }
    }
}
