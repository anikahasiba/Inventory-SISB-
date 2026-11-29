using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Manager
{
    [Authorize(Roles = "Owner,Manager")]
    public class MAssistantController : Controller
    {
        public IActionResult Index()
        {
            TempData["Info"] = "The AI assistant endpoint is not configured yet.";
            return RedirectToAction("Index", "Dashboard");
        }
    }
}