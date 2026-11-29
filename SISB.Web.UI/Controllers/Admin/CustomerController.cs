using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager,Sales Staff")]
    public class CustomerController : Controller
    {
        private readonly ICustomerFacade _customerFacade;

        public CustomerController(ICustomerFacade customerFacade)
        {
            _customerFacade = customerFacade;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search)
        {
            var allCustomers = await _customerFacade.GetCustomersAsync();

            // Summary cards show the full customer ledger, not the filtered rows.
            ViewBag.TotalCustomers = allCustomers.Count;
            ViewBag.ActiveCustomers = allCustomers.Count(c => c.IsActive);
            ViewBag.TotalDues = allCustomers.Where(c => c.DueBalance > 0).Sum(c => c.DueBalance);
            ViewBag.CustomersWithDue = allCustomers.Count(c => c.DueBalance > 0);
            ViewBag.CreditGiven = allCustomers.Sum(c => c.CreditLimit);
            ViewBag.NearCreditLimit = allCustomers.Count(c =>
                c.IsActive && c.CreditLimit > 0 &&
                c.DueBalance >= c.CreditLimit * 0.8m);

            var customers = allCustomers.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();
                customers = customers.Where(c =>
                    c.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    (c.Phone != null && c.Phone.Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                    (c.Email != null && c.Email.Contains(search, StringComparison.OrdinalIgnoreCase)));
            }

            ViewBag.Search = search;
            return View(customers.OrderBy(c => c.Name).ToList());
        }

        [HttpGet]
        public IActionResult Create()
            => View(new Customer { IsActive = true, CreditLimit = 0, DueBalance = 0 });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Customer customer)
        {
            ModelState.Remove(nameof(customer.DueBalance));
            if (customer.CreditLimit < 0)
                ModelState.AddModelError(nameof(customer.CreditLimit), "Credit limit cannot be negative.");

            if (!ModelState.IsValid)
                return View(customer);

            try
            {
                await _customerFacade.AddCustomerAsync(customer);
                TempData["Success"] = "Customer added successfully.";
                return RedirectToAction(nameof(Index));
            }
            catch (ArgumentException ex)
            {
                ModelState.AddModelError("", ex.Message);
                return View(customer);
            }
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
            if (id != customer.CustomerId)
                return BadRequest();

            ModelState.Remove(nameof(customer.DueBalance));
            if (customer.CreditLimit < 0)
                ModelState.AddModelError(nameof(customer.CreditLimit), "Credit limit cannot be negative.");

            if (!ModelState.IsValid)
                return View(customer);

            var updated = await _customerFacade.UpdateCustomerAsync(customer);
            if (!updated)
            {
                ModelState.AddModelError("", "Customer could not be updated.");
                return View(customer);
            }

            TempData["Success"] = "Customer updated successfully.";
            return RedirectToAction(nameof(Index));
        }
    }
}