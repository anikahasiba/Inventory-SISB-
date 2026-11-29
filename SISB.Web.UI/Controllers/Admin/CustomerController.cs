using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Web.UI.Controllers.Admin
{
    [Authorize(Roles = "Owner,Manager,Sales Staff")]
    public class CustomerController : Controller
    {
        private readonly IAuditLogFacade _auditLogFacade;
        private readonly ICustomerFacade _customerFacade;
        private readonly IAuditLogFacade _auditLogFacade;
        public CustomerController(ICustomerFacade customerFacade, IAuditLogFacade auditLogFacade)
        {
            _customerFacade = customerFacade;
            _auditLogFacade = auditLogFacade;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search)
        {
            var allCustomers = await _customerFacade.GetCustomersAsync();
            ViewBag.TotalCustomers = allCustomers.Count;
            ViewBag.ActiveCustomers = allCustomers.Count(c => c.IsActive);
            ViewBag.TotalDues = allCustomers.Where(c => c.DueBalance > 0).Sum(c => c.DueBalance);
            ViewBag.CreditGiven = allCustomers.Sum(c => c.CreditLimit);
            ViewBag.NearCreditLimit = allCustomers.Count(c => c.CreditLimit > 0 && c.DueBalance >= c.CreditLimit * 0.8m);

            var customers = allCustomers.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                customers = customers.Where(c =>
                    c.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (c.Phone != null && c.Phone.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                    (c.Email != null && c.Email.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }
            ViewBag.Search = search;
            return View(customers.OrderBy(c => c.Name).ToList());
        }

        [HttpGet]
        public IActionResult Create() => View(new Customer { IsActive = true, CreditLimit = 0, DueBalance = 0 });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Customer customer)
        {
            ModelState.Remove(nameof(customer.DueBalance));
            if (!ModelState.IsValid) return View(customer);
            if (customer.CreditLimit < 0)
            {
                ModelState.AddModelError(nameof(customer.CreditLimit), "Credit limit cannot be negative.");
                return View(customer);
            }

            if (User.IsInRole("Sales Staff")) customer.CreditLimit = 0;
            try
            {
                customer.Name = customer.Name.Trim();
                customer.Phone = customer.Phone?.Trim();
                customer.Email = customer.Email?.Trim();
                customer.Address = customer.Address?.Trim();
                customer.DueBalance = 0;
                customer.IsActive = true;
                await _customerFacade.AddCustomerAsync(customer);
                await WriteAuditAsync("Create", null, $"CustomerId={customer.CustomerId}; Name={customer.Name}; Phone={customer.Phone}");
                TempData["Success"] = "Customer added successfully.";
                return RedirectToAction(nameof(Index));
            }
            catch (ArgumentException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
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
            if (id != customer.CustomerId) return BadRequest();
            ModelState.Remove(nameof(customer.DueBalance));
            if (!ModelState.IsValid) return View(customer);
            if (customer.CreditLimit < 0)
            {
                ModelState.AddModelError(nameof(customer.CreditLimit), "Credit limit cannot be negative.");
                return View(customer);
            }

            var existing = await _customerFacade.GetCustomerByIdAsync(id);
            if (existing == null) return NotFound();

            if (User.IsInRole("Sales Staff"))
            {
                customer.CreditLimit = existing.CreditLimit;
                customer.IsActive = existing.IsActive;
            }

            if (customer.CreditLimit > 0 && existing.DueBalance > customer.CreditLimit)
            {
                ModelState.AddModelError(nameof(customer.CreditLimit), "Credit limit cannot be lower than the customer's current outstanding due.");
                return View(customer);
            }

            var oldValue = $"Name={existing.Name}; CreditLimit={existing.CreditLimit:N2}; IsActive={existing.IsActive}";
            if (!await _customerFacade.UpdateCustomerAsync(customer)) return NotFound();
            await WriteAuditAsync("Update", oldValue, $"Name={customer.Name}; CreditLimit={customer.CreditLimit:N2}; IsActive={customer.IsActive}");
            TempData["Success"] = "Customer updated. Outstanding due was preserved.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(int id, bool isActive)
        {
            if (!User.IsInRole("Owner") && !User.IsInRole("Manager")) return Forbid();
            var customer = await _customerFacade.GetCustomerByIdAsync(id);
            if (customer == null) return NotFound();
            var previousState = customer.IsActive;
            customer.IsActive = isActive;
            if (!await _customerFacade.UpdateCustomerAsync(customer)) return NotFound();
            await WriteAuditAsync(isActive ? "Activate" : "Deactivate", $"IsActive={previousState}", $"IsActive={isActive}; CustomerId={id}; Name={customer.Name}");
            TempData["Success"] = isActive ? "Customer reactivated." : "Customer deactivated. Historical sales and balances were retained.";
            return RedirectToAction(nameof(Index));
        }

        private Task WriteAuditAsync(string action, string? oldValue, string? newValue)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Task.CompletedTask;

            return _auditLogFacade.AddAuditLogAsync(new AuditLog
            {
                UserId = userId,
                Entity = "Customer",
                Action = action,
                OldValue = oldValue,
                NewValue = newValue,
                CreatedAt = DateTime.UtcNow
            });
        }

    }
}