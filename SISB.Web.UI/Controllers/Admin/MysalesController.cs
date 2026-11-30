using Microsoft.AspNetCore.Authorization;
﻿using Microsoft.AspNetCore.Mvc;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Sales Staff")]

    public class MysalesController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
