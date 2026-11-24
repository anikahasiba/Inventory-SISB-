using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers
{
    public class AccountController : Controller
    {
        public IActionResult Login()
        {
            return View();
        }
    }
}
