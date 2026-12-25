using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Manager;

[Authorize(Roles = "Owner,Manager")]
public sealed class MAssistantController : Controller
{
    // Keep the existing /MAssistant URL working, but route it to the
    // connected assistant instead of the old hard-coded demo chat.
    [HttpGet]
    public IActionResult Index()
    {
        return RedirectToAction("Index", "Assistant");
    }
}
