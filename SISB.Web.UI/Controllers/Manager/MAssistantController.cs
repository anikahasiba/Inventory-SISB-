using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Manager
{
[Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager")]
    public class MAssistantController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
