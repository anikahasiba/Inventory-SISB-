using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager")]
    public class CustomerController : Controller
    {
        private readonly ICustomerFacade _customerFacade;

        public CustomerController(ICustomerFacade customerFacade) =>
            _customerFacade = customerFacade;

        [HttpGet]
        public async Task<IActionResult> Index(string? search, bool showInactive = false)
        {
            var all = await _customerFacade.GetCustomersAsync();

            // Summary cards always represent the full customer base, not the current filter.
            ViewBag.TotalCustomers = all.Count;
            ViewBag.ActiveCustomers = all.Count(c => c.IsActive);
            ViewBag.TotalDues = all.Where(c => c.DueBalance > 0).Sum(c => c.DueBalance);
            ViewBag.CreditGiven = all.Sum(c => c.CreditLimit);
            ViewBag.NearCreditLimit = all.Count(c =>
                c.IsActive && c.CreditLimit > 0 && c.DueBalance >= c.CreditLimit * 0.8m);

            var customers = all.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                customers = customers.Where(c =>
                    c.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (c.Phone?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (c.Email?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            if (!showInactive)
                customers = customers.Where(c => c.IsActive);

            ViewBag.Search = search;
            ViewBag.ShowInactive = showInactive;
            return View(customers.OrderBy(c => c.Name).ToList());
        }

        [HttpGet]
        public IActionResult Create() =>
            View(new Customer { IsActive = true, CreditLimit = 0m, DueBalance = 0m });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Customer customer)
        {
            ModelState.Remove(nameof(customer.DueBalance));
            if (customer.CreditLimit < 0)
                ModelState.AddModelError(nameof(customer.CreditLimit), "Credit limit cannot be negative.");

            if (!ModelState.IsValid)
                return View(customer);

            customer.DueBalance = 0m;
            customer.IsActive = true;
            await _customerFacade.AddCustomerAsync(customer);
            TempData["Success"] = "Customer created successfully.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var customer = await _customerFacade.GetCustomerByIdAsync(id);
            return customer == null ? NotFound() : View(customer);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Customer customer)
        {
            if (id != customer.CustomerId) return BadRequest();

            ModelState.Remove(nameof(customer.DueBalance));
            if (customer.CreditLimit < 0)
                ModelState.AddModelError(nameof(customer.CreditLimit), "Credit limit cannot be negative.");

            if (!ModelState.IsValid)
                return View(customer);

            var updated = await _customerFacade.UpdateCustomerAsync(customer);
            if (!updated) return NotFound();

            TempData["Success"] = "Customer updated successfully.";
            return RedirectToAction(nameof(Index), new { showInactive = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(int id, bool isActive)
        {
            var customer = await _customerFacade.GetCustomerByIdAsync(id);
            if (customer == null) return NotFound();

            customer.IsActive = isActive;
            var updated = await _customerFacade.UpdateCustomerAsync(customer);
            if (!updated) return NotFound();

            TempData["Success"] = isActive ? "Customer reactivated." : "Customer deactivated.";
            return RedirectToAction(nameof(Index), new { showInactive = true });
        }
    }
}
