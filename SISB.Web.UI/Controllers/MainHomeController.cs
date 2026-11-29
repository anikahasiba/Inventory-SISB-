using Microsoft.AspNetCore.Authorization;
﻿using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace SISB.Web.UI.Controllers
{
    [AllowAnonymous]
    [AllowAnonymous]
    public class MainHomeController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
