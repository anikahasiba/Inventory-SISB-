using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager,Sales Staff")]
    public class AssistantController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
