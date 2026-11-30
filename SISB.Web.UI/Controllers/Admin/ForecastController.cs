using Microsoft.AspNetCore.Authorization;
﻿using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager")]

    public class ForecastController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
