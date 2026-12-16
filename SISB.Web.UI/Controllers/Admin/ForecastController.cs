using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Admin
{
[Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager")]
    public class ForecastController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
