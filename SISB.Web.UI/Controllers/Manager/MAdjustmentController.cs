using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Manager
{
    [Authorize(Roles = "Owner,Manager")]
    public class MAdjustmentController : Controller
    {
        public IActionResult Index()
        {
            // The live approval workflow is implemented in StockController.
            return RedirectToAction("Index", "Stock");
        }
    }
}
