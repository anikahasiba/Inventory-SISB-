using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize]
    public sealed class ForecastController : Controller
    {
        public IActionResult Index() => RedirectToAction("Index", "Reorder");
    }
}
