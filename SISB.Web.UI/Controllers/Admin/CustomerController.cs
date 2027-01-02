using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Framework.Time;
using SISB.Web.UI.ViewModels.Payments;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin
{
[Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager")]
    public class CustomerController : Controller
    {
        private readonly ICustomerFacade _customerFacade;
        private readonly ISaleFacade _saleFacade;
        private readonly ICustomerPaymentFacade _customerPaymentFacade;

        public CustomerController(
            ICustomerFacade customerFacade,
            ISaleFacade saleFacade,
            ICustomerPaymentFacade customerPaymentFacade)
        {
            _customerFacade = customerFacade;
            _saleFacade = saleFacade;
            _customerPaymentFacade = customerPaymentFacade;
        }

        // =========================
        // READ
        // =========================
        [HttpGet]
        public async Task<IActionResult> Index(string? search, int page = 1)
        {
            var customers = await _customerFacade.GetCustomersAsync();

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();

                customers = customers
                    .Where(c =>
                        c.Name.Contains(
                            search,
                            StringComparison.OrdinalIgnoreCase) ||
                        (c.Phone != null &&
                         c.Phone.Contains(search)))
                    .ToList();
            }

            ViewBag.Search = search;

            ViewBag.TotalCustomers = customers.Count;

            ViewBag.ActiveCustomers =
                customers.Count(c => c.IsActive);

            ViewBag.TotalDues = customers
                .Where(c => c.DueBalance > 0)
                .Sum(c => c.DueBalance);

            ViewBag.CreditGiven = customers
                .Sum(c => c.CreditLimit);

            ViewBag.NearCreditLimit = customers.Count(c =>
                c.CreditLimit > 0 &&
                c.DueBalance >= c.CreditLimit * 0.8m);

            ViewBag.CustomersWithDue = customers.Count(c => c.DueBalance > 0m);

            customers = customers.OrderBy(c => c.Name).ToList();
            const int pageSize = 10;
            var totalItems = customers.Count;
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            ViewBag.PageNumber = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalItems = totalItems;
            ViewBag.TotalPages = totalPages;
            return View(customers.Skip((page - 1) * pageSize).Take(pageSize).ToList());
        }

        // =========================
        // CREATE - GET
        // =========================
        [HttpGet]
        public IActionResult Create()
        {
            var customer = new Customer
            {
                IsActive = true,
                CreditLimit = 0,
                DueBalance = 0
            };

            return View(customer);
        }

        // =========================
        // CREATE - POST
        // =========================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Customer customer)
        {
            NormalizeContactFields(customer);
            RequireContactFields(customer);
            ModelState.Remove(nameof(customer.DueBalance));

            if (!ModelState.IsValid)
                return View(customer);

            try
            {
                await _customerFacade.AddCustomerAsync(customer);

                TempData["Success"] =
                    "Customer added successfully!";

                return RedirectToAction(nameof(Index));
            }
            catch (ArgumentException ex)
            {
                ModelState.AddModelError("", ex.Message);

                return View(customer);
            }
        }

        // =========================
        // EDIT - GET
        // =========================
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var customer = await _customerFacade
                .GetCustomerByIdAsync(id);

            if (customer == null)
                return NotFound();

            return View(customer);
        }

        // =========================
        // EDIT - POST
        // =========================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id,
            Customer customer)
        {
            if (id != customer.CustomerId)
                return BadRequest();

            NormalizeContactFields(customer);
            RequireContactFields(customer);
            ModelState.Remove(nameof(customer.DueBalance));

            if (!ModelState.IsValid)
                return View(customer);

            var result = await _customerFacade
                .UpdateCustomerAsync(customer);

            if (!result)
            {
                ModelState.AddModelError(
                    "",
                    "Customer could not be updated.");

                return View(customer);
            }

            TempData["Success"] =
                "Customer updated successfully!";

            return RedirectToAction(nameof(Index));
        }

        // Collect a customer payment against one outstanding invoice.
        [HttpGet]
        public async Task<IActionResult> CollectPayment(int? customerId = null)
        {
            await LoadOutstandingSales(customerId);
            return View(new CustomerPaymentCreateViewModel
            {
                PaymentDate = DateOnly.FromDateTime(BangladeshTime.Today)
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CollectPayment(CustomerPaymentCreateViewModel model)
        {
            var sale = model.SaleId > 0
                ? await _saleFacade.GetSaleByIdAsync(model.SaleId)
                : null;

            if (sale == null || !sale.CustomerId.HasValue)
                ModelState.AddModelError(nameof(model.SaleId), "Select a valid outstanding customer invoice.");

            if (model.PaymentMethod is null ||
                !Enum.IsDefined(typeof(PaymentMethod), model.PaymentMethod.Value) ||
                model.PaymentMethod.Value is PaymentMethod.Credit or PaymentMethod.SslCommerz)
                ModelState.AddModelError(nameof(model.PaymentMethod), "Choose Cash, Card or Mobile Banking.");

            if ((model.PaymentMethod == PaymentMethod.Card || model.PaymentMethod == PaymentMethod.MobileBanking) &&
                string.IsNullOrWhiteSpace(model.ReferenceNumber))
                ModelState.AddModelError(nameof(model.ReferenceNumber), "Enter the transaction/reference number for Card or Mobile Banking.");

            if (!ModelState.IsValid || sale == null || !sale.CustomerId.HasValue)
            {
                await LoadOutstandingSales();
                return View(model);
            }

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var paymentDate = BangladeshTime.ToUtc(
                DateTime.SpecifyKind(model.PaymentDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified));

            var payment = new CustomerPayment
            {
                CustomerId = sale.CustomerId.Value,
                SaleId = sale.SaleId,
                ReceivedBy = userId,
                Amount = model.Amount,
                PaymentMethod = model.PaymentMethod!.Value,
                PaymentDate = paymentDate,
                ReferenceNumber = string.IsNullOrWhiteSpace(model.ReferenceNumber)
                    ? null
                    : model.ReferenceNumber.Trim()
            };

            try
            {
                await _customerPaymentFacade.AddCustomerPaymentAsync(payment);
                TempData["Success"] = $"Payment of ৳{payment.Amount:N2} recorded against invoice {sale.InvoiceNo}.";
                return RedirectToAction(nameof(PaymentHistory), new { id = sale.CustomerId.Value });
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                await LoadOutstandingSales();
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> PaymentHistory(int id)
        {
            var customer = await _customerFacade.GetCustomerByIdAsync(id);
            if (customer == null)
                return NotFound();

            ViewBag.Customer = customer;
            var payments = (await _customerPaymentFacade.GetCustomerPaymentsAsync())
                .Where(payment => payment.CustomerId == id)
                .OrderByDescending(payment => payment.PaymentDate)
                .ToList();

            return View(payments);
        }

        private async Task LoadOutstandingSales(int? customerId = null)
        {
            var sales = (await _saleFacade.GetSalesAsync())
                .Where(sale =>
                    sale.CustomerId.HasValue &&
                    (sale.Status == SaleStatus.Confirmed || sale.Status == SaleStatus.PartiallyReturned) &&
                    sale.Total > sale.PaidAmount &&
                    (!customerId.HasValue || sale.CustomerId == customerId.Value))
                .OrderByDescending(sale => sale.SaleDate)
                .ToList();

            ViewBag.OutstandingSales = sales;
        }

        private void RequireContactFields(Customer customer)
        {
            if (string.IsNullOrWhiteSpace(customer.Phone))
                ModelState.AddModelError(nameof(customer.Phone), "Customer phone is required.");

            if (string.IsNullOrWhiteSpace(customer.Email))
                ModelState.AddModelError(nameof(customer.Email), "Customer email is required.");
        }

        private static void NormalizeContactFields(Customer customer)
        {
            customer.Name = (customer.Name ?? string.Empty).Trim();
            customer.Phone = string.IsNullOrWhiteSpace(customer.Phone) ? null : customer.Phone.Trim();
            customer.Email = string.IsNullOrWhiteSpace(customer.Email) ? null : customer.Email.Trim();
        }
    }
}