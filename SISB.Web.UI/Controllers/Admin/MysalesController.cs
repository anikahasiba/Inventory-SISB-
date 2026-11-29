using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager,Sales Staff")]
    public class MysalesController : Controller
    {
        // My Sales is now a filter of the real Sales ledger.
        // Keep the legacy URL working without serving hard-coded sample transactions.
        public IActionResult Index()
        {
            return RedirectToAction("Index", "Sales");
        }
    }
}