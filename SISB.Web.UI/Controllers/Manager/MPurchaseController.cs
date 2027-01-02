using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Manager
{
[Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager")]
    public class MPurchaseController : Controller
    {
        public IActionResult Index()
        {
            return RedirectToAction("Index", "Purchase");
        }
    }
}
