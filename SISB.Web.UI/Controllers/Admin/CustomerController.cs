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

        public CustomerController(ICustomerFacade customerFacade)
        {
            _customerFacade = customerFacade;
        }

        // CUSTOMER LIST
        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            bool showInactive = false,
            int page = 1)
        {
            var all = await _customerFacade.GetCustomersAsync();

            // SUMMARY CARDS
            ViewBag.TotalCustomers = all.Count;

            ViewBag.ActiveCustomers =
                all.Count(c => c.IsActive);

            ViewBag.TotalDues =
                all.Where(c => c.DueBalance > 0)
                   .Sum(c => c.DueBalance);

            ViewBag.CreditGiven =
                all.Sum(c => c.CreditLimit);

            ViewBag.NearCreditLimit =
                all.Count(c =>
                    c.IsActive &&
                    c.CreditLimit > 0 &&
                    c.DueBalance >= c.CreditLimit * 0.8m);

            // SEARCH
            var customers = all.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();

                customers = customers.Where(c =>
                    c.Name.Contains(
                        term,
                        StringComparison.OrdinalIgnoreCase) ||

                    (c.Phone?.Contains(
                        term,
                        StringComparison.OrdinalIgnoreCase) ?? false) ||

                    (c.Email?.Contains(
                        term,
                        StringComparison.OrdinalIgnoreCase) ?? false));
            }

            // ACTIVE / INACTIVE FILTER
            if (!showInactive)
            {
                customers = customers.Where(c => c.IsActive);
            }

            ViewBag.Search = search;
            ViewBag.ShowInactive = showInactive;

            const int pageSize = 10;
            var filteredCustomers = customers.OrderBy(c => c.Name).ToList();
            var totalPages = Math.Max(1, (int)Math.Ceiling(filteredCustomers.Count / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);

            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = filteredCustomers.Count;
            ViewBag.TotalPages = totalPages;

            return View(filteredCustomers
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList());
        }

        // CREATE GET
        [HttpGet]
        public IActionResult Create()
        {
            return View(new Customer
            {
                IsActive = true,
                CreditLimit = 0m,
                DueBalance = 0m
            });
        }

        // CREATE POST
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Customer customer)
        {
            ModelState.Remove(nameof(customer.DueBalance));

            if (customer.CreditLimit < 0)
            {
                ModelState.AddModelError(
                    nameof(customer.CreditLimit),
                    "Credit limit cannot be negative.");
            }

            if (!ModelState.IsValid)
                return View(customer);

            customer.DueBalance = 0m;
            customer.IsActive = true;

            await _customerFacade.AddCustomerAsync(customer);

            TempData["Success"] = "Customer created successfully.";

            return RedirectToAction(nameof(Index));
        }

        // EDIT GET
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var customer =
                await _customerFacade.GetCustomerByIdAsync(id);

            if (customer == null)
                return NotFound();

            return View(customer);
        }

        // EDIT POST
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Customer customer)
        {
            if (id != customer.CustomerId)
                return BadRequest();

            ModelState.Remove(nameof(customer.DueBalance));

            if (customer.CreditLimit < 0)
            {
                ModelState.AddModelError(
                    nameof(customer.CreditLimit),
                    "Credit limit cannot be negative.");
            }

            if (!ModelState.IsValid)
                return View(customer);

            var updated =
                await _customerFacade.UpdateCustomerAsync(customer);

            if (!updated)
                return NotFound();

            TempData["Success"] = "Customer updated successfully.";

            return RedirectToAction(
                nameof(Index),
                new { showInactive = true });
        }

        // ACTIVATE / DEACTIVATE POST
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(int id, bool isActive)
        {
            var updated =
                await _customerFacade.SetCustomerActiveAsync(id, isActive);

            if (!updated)
                return NotFound();

            TempData["Success"] = isActive
                ? "Customer reactivated successfully."
                : "Customer deactivated successfully.";

            return RedirectToAction(
                nameof(Index),
                new { showInactive = true });
        }
    }
}