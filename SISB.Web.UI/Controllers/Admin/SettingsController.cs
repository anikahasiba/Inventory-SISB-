using Microsoft.AspNetCore.Authorization;
﻿using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner")]

    public class SettingsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
