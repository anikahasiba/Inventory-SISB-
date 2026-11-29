using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Manager
{
    [Authorize(Roles = "Owner,Manager")]
    public class MAdjustment : Controller
    {
        public IActionResult Index()
        {
            return RedirectToAction("Index", "Stock");
        }
    }
}
