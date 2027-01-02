using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Web.UI.Security;
using SISB.Web.UI.ViewModels.SupplierPortal;
using SISB.Framework.Time;

namespace SISB.Web.UI.Controllers;

[Authorize(Roles = SisbRoles.Supplier)]
public sealed class SupplierPortalController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly IWebHostEnvironment _environment;

    public SupplierPortalController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IWebHostEnvironment environment)
    {
        _db = db;
        _userManager = userManager;
        _signInManager = signInManager;
        _environment = environment;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var supplierId = await GetSupplierIdAsync();
        if (!supplierId.HasValue)
            return Forbid();

        var supplier = await _db.Suppliers.AsNoTracking()
            .FirstOrDefaultAsync(s => s.SupplierId == supplierId.Value && s.IsActive);
        if (supplier == null)
            return Forbid();

        var orders = await SupplierOrders(supplierId.Value)
            .OrderByDescending(p => p.OrderDate)
            .Take(8)
            .ToListAsync();

        var allOrders = await _db.PurchaseOrders.AsNoTracking()
            .Where(p => p.SupplierId == supplierId.Value &&
                p.Status != PurchaseOrderStatus.Draft &&
                p.Status != PurchaseOrderStatus.Cancelled)
            .Select(p => new { p.SupplierResponseStatus, p.SupplierDeliveryStatus })
            .ToListAsync();

        var receivedValue = await _db.PurchaseOrderItems.AsNoTracking()
            .Where(i => i.PurchaseOrder.SupplierId == supplierId.Value)
            .SumAsync(i => (decimal?)(i.QtyReceived * i.UnitCost)) ?? 0m;

        var paidValue = await _db.SupplierPayments.AsNoTracking()
            .Where(p => p.SupplierId == supplierId.Value &&
                p.PaymentStatus.ToUpper() == "COMPLETED")
            .SumAsync(p => (decimal?)p.Amount) ?? 0m;

        var model = new SupplierDashboardViewModel
        {
            Supplier = supplier,
            RecentOrders = orders,
            TotalOrders = allOrders.Count,
            PendingConfirmations = allOrders.Count(p => p.SupplierResponseStatus == "Pending"),
            ConfirmedOrders = allOrders.Count(p => p.SupplierResponseStatus == "Confirmed"),
            DispatchedOrders = allOrders.Count(p => p.SupplierDeliveryStatus == "Dispatched"),
            TotalPaid = paidValue,
            TotalPayable = Math.Max(0m, receivedValue - paidValue)
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Orders()
    {
        var supplierId = await GetSupplierIdAsync();
        if (!supplierId.HasValue)
            return Forbid();

        return View(await SupplierOrders(supplierId.Value)
            .OrderByDescending(p => p.OrderDate)
            .ToListAsync());
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var supplierId = await GetSupplierIdAsync();
        if (!supplierId.HasValue)
            return Forbid();

        var order = await SupplierOrders(supplierId.Value)
            .FirstOrDefaultAsync(p => p.PurchaseOrderId == id);
        return order == null ? NotFound() : View(order);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Respond(int id, string response, string? reason)
    {
        var supplierId = await GetSupplierIdAsync();
        if (!supplierId.HasValue)
            return Forbid();

        var order = await _db.PurchaseOrders.FirstOrDefaultAsync(p =>
            p.PurchaseOrderId == id && p.SupplierId == supplierId.Value);
        if (order == null)
            return NotFound();

        if (order.Status != PurchaseOrderStatus.Approved)
        {
            TempData["Error"] = "Only an approved order with no goods received is open for supplier confirmation.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (await _db.GoodsReceipts.AnyAsync(r => r.PurchaseOrderId == id))
        {
            TempData["Error"] = "A supplier response cannot be changed after goods receipt has started.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (order.SupplierResponseStatus != "Pending" &&
            order.SupplierResponseStatus != "ChangeRequested")
        {
            TempData["Error"] = "This purchase order already has a final supplier response.";
            return RedirectToAction(nameof(Details), new { id });
        }

        response = (response ?? string.Empty).Trim();
        if (response is not ("Confirmed" or "Rejected" or "ChangeRequested"))
            return BadRequest();

        reason = (reason ?? string.Empty).Trim();
        if (response != "Confirmed" && string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "Please provide a reason for rejecting the order or requesting changes.";
            return RedirectToAction(nameof(Details), new { id });
        }

        order.SupplierResponseStatus = response;
        order.SupplierResponseReason = string.IsNullOrWhiteSpace(reason) ? null : reason;
        order.SupplierRespondedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        TempData["Success"] = response switch
        {
            "Confirmed" => "Purchase order confirmed. Your confirmation has been recorded.",
            "Rejected" => "Purchase order rejection has been sent to SmartStock.",
            _ => "Your change request has been sent to SmartStock."
        };
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateDelivery(
        int id,
        string deliveryStatus,
        DateTime? dispatchDate,
        DateOnly? expectedArrivalDate,
        string? deliveryReference,
        string? notes)
    {
        var supplierId = await GetSupplierIdAsync();
        if (!supplierId.HasValue)
            return Forbid();

        var order = await _db.PurchaseOrders.FirstOrDefaultAsync(p =>
            p.PurchaseOrderId == id && p.SupplierId == supplierId.Value);
        if (order == null)
            return NotFound();

        if (order.SupplierResponseStatus != "Confirmed")
        {
            TempData["Error"] = "Confirm the purchase order before updating delivery information.";
            return RedirectToAction(nameof(Details), new { id });
        }

        deliveryStatus = (deliveryStatus ?? string.Empty).Trim();
        if (deliveryStatus is not ("Preparing" or "Dispatched" or "Arrived"))
            return BadRequest();

        var today = DateOnly.FromDateTime(BangladeshTime.Today);
        var dispatchLocalDate = dispatchDate.HasValue
            ? DateOnly.FromDateTime(dispatchDate.Value)
            : (DateOnly?)null;

        if (deliveryStatus == "Dispatched" && !dispatchDate.HasValue)
        {
            TempData["Error"] = "Enter the dispatch date before marking goods as dispatched.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (dispatchLocalDate.HasValue && dispatchLocalDate.Value > today)
        {
            TempData["Error"] = "Dispatch date cannot be in the future.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (expectedArrivalDate.HasValue &&
            deliveryStatus != "Arrived" &&
            expectedArrivalDate.Value < today)
        {
            TempData["Error"] = "Expected arrival date cannot be in the past until the goods have arrived.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (expectedArrivalDate.HasValue &&
            deliveryStatus == "Arrived" &&
            expectedArrivalDate.Value > today)
        {
            TempData["Error"] = "Arrival date cannot be in the future.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (dispatchLocalDate.HasValue &&
            expectedArrivalDate.HasValue &&
            expectedArrivalDate.Value < dispatchLocalDate.Value)
        {
            TempData["Error"] = "Expected arrival date cannot be before the dispatch date.";
            return RedirectToAction(nameof(Details), new { id });
        }

        order.SupplierDeliveryStatus = deliveryStatus;
        order.SupplierDispatchDate = dispatchDate.HasValue
            ? BangladeshTime.ToUtc(DateTime.SpecifyKind(dispatchDate.Value.Date, DateTimeKind.Unspecified))
            : null;
        order.SupplierExpectedArrivalDate = expectedArrivalDate;
        order.SupplierDeliveryReference = string.IsNullOrWhiteSpace(deliveryReference)
            ? null : deliveryReference.Trim();
        order.SupplierDeliveryNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        await _db.SaveChangesAsync();

        TempData["Success"] = "Delivery information updated. Stock will change only after the business records a Goods Receipt (GRN).";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Invoices()
    {
        var supplierId = await GetSupplierIdAsync();
        if (!supplierId.HasValue)
            return Forbid();

        var invoices = await _db.SupplierInvoices.AsNoTracking()
            .Include(i => i.PurchaseOrder)
            .Where(i => i.SupplierId == supplierId.Value)
            .OrderByDescending(i => i.SubmittedAt)
            .ToListAsync();
        return View(invoices);
    }

    [HttpGet]
    public async Task<IActionResult> CreateInvoice()
    {
        var supplierId = await GetSupplierIdAsync();
        if (!supplierId.HasValue)
            return Forbid();

        await LoadEligibleOrdersAsync(supplierId.Value);
        return View(new SupplierInvoiceCreateViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateInvoice(SupplierInvoiceCreateViewModel model)
    {
        var supplierId = await GetSupplierIdAsync();
        if (!supplierId.HasValue)
            return Forbid();

        model.InvoiceNumber = (model.InvoiceNumber ?? string.Empty).Trim();
        model.Notes = string.IsNullOrWhiteSpace(model.Notes) ? null : model.Notes.Trim();

        var order = await _db.PurchaseOrders.FirstOrDefaultAsync(p =>
            p.PurchaseOrderId == model.PurchaseOrderId &&
            p.SupplierId == supplierId.Value &&
            p.SupplierResponseStatus == "Confirmed" &&
            p.Status != PurchaseOrderStatus.Cancelled &&
            p.Status != PurchaseOrderStatus.Draft);

        if (order == null)
            ModelState.AddModelError(nameof(model.PurchaseOrderId), "Select a confirmed purchase order belonging to your supplier account.");

        if (!string.IsNullOrWhiteSpace(model.InvoiceNumber) &&
            await _db.SupplierInvoices.AnyAsync(i =>
                i.SupplierId == supplierId.Value &&
                i.InvoiceNumber.ToUpper() == model.InvoiceNumber.ToUpper()))
        {
            ModelState.AddModelError(nameof(model.InvoiceNumber), "You have already submitted an invoice with this number.");
        }

        var extension = model.InvoiceFile == null ? string.Empty :
            Path.GetExtension(model.InvoiceFile.FileName).ToLowerInvariant();
        var allowedExtensions = new[] { ".pdf", ".jpg", ".jpeg", ".png" };
        if (model.InvoiceFile != null &&
            (!allowedExtensions.Contains(extension) || model.InvoiceFile.Length > 5 * 1024 * 1024 || model.InvoiceFile.Length == 0))
        {
            ModelState.AddModelError(nameof(model.InvoiceFile), "Upload a non-empty PDF, JPG or PNG file no larger than 5 MB.");
        }

        if (!ModelState.IsValid)
        {
            await LoadEligibleOrdersAsync(supplierId.Value);
            return View(model);
        }

        var storageDirectory = Path.Combine(_environment.ContentRootPath, "App_Data", "SupplierInvoices");
        Directory.CreateDirectory(storageDirectory);
        var storedName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(storageDirectory, storedName);

        await using (var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await model.InvoiceFile!.CopyToAsync(stream);
        }

        var invoice = new SupplierInvoice
        {
            SupplierId = supplierId.Value,
            PurchaseOrderId = order!.PurchaseOrderId,
            InvoiceNumber = model.InvoiceNumber,
            InvoiceDate = model.InvoiceDate,
            Amount = model.Amount,
            DocumentPath = storedName,
            Notes = model.Notes,
            Status = "Submitted",
            SubmittedAt = DateTime.UtcNow
        };

        try
        {
            _db.SupplierInvoices.Add(invoice);
            await _db.SaveChangesAsync();
        }
        catch
        {
            if (System.IO.File.Exists(fullPath))
                System.IO.File.Delete(fullPath);
            throw;
        }

        TempData["Success"] = "Invoice submitted for internal review.";
        return RedirectToAction(nameof(Invoices));
    }

    [HttpGet]
    public async Task<IActionResult> DownloadInvoice(int id)
    {
        var supplierId = await GetSupplierIdAsync();
        if (!supplierId.HasValue)
            return Forbid();

        var invoice = await _db.SupplierInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.SupplierInvoiceId == id && i.SupplierId == supplierId.Value);
        if (invoice?.DocumentPath == null)
            return NotFound();

        var fullPath = Path.Combine(_environment.ContentRootPath, "App_Data", "SupplierInvoices",
            Path.GetFileName(invoice.DocumentPath));
        if (!System.IO.File.Exists(fullPath))
            return NotFound();

        var contentType = Path.GetExtension(fullPath).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };
        return PhysicalFile(fullPath, contentType, $"Invoice-{invoice.InvoiceNumber}{Path.GetExtension(fullPath)}");
    }

    [HttpGet]
    public async Task<IActionResult> Payments()
    {
        var supplierId = await GetSupplierIdAsync();
        if (!supplierId.HasValue)
            return Forbid();

        var payments = await _db.SupplierPayments.AsNoTracking()
            .Include(p => p.PurchaseOrder)
            .Where(p => p.SupplierId == supplierId.Value)
            .OrderByDescending(p => p.PaymentDate)
            .ToListAsync();
        return View(payments);
    }

    [HttpGet]
    public IActionResult ChangePassword()
    {
        ViewData["Title"] = "Change Password";
        return View(new SupplierChangePasswordViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(SupplierChangePasswordViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = await _userManager.GetUserAsync(User);
        if (user == null || !user.SupplierId.HasValue ||
            !await _userManager.IsInRoleAsync(user, SisbRoles.Supplier))
            return Forbid();

        var result = await _userManager.ChangePasswordAsync(
            user, model.CurrentPassword, model.NewPassword);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        await _signInManager.RefreshSignInAsync(user);
        TempData["Success"] = "Your password has been changed successfully.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpGet]
    public async Task<IActionResult> Profile()
    {
        var supplierId = await GetSupplierIdAsync();
        if (!supplierId.HasValue)
            return Forbid();

        var supplier = await _db.Suppliers.AsNoTracking()
            .FirstOrDefaultAsync(s => s.SupplierId == supplierId.Value);
        return supplier == null ? NotFound() : View(supplier);
    }

    private IQueryable<PurchaseOrder> SupplierOrders(int supplierId) =>
        _db.PurchaseOrders.AsNoTracking()
            .Include(p => p.Items)
                .ThenInclude(i => i.Product)
            .Where(p => p.SupplierId == supplierId &&
                p.Status != PurchaseOrderStatus.Draft &&
                p.Status != PurchaseOrderStatus.Cancelled);

    private async Task<int?> GetSupplierIdAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null || !user.SupplierId.HasValue ||
            !await _userManager.IsInRoleAsync(user, SisbRoles.Supplier))
            return null;

        var linkedSupplierIsActive = await _db.Suppliers.AsNoTracking()
            .AnyAsync(s => s.SupplierId == user.SupplierId.Value && s.IsActive);
        if (!linkedSupplierIsActive)
            return null;

        return user.SupplierId.Value;
    }

    private async Task LoadEligibleOrdersAsync(int supplierId)
    {
        var orders = await _db.PurchaseOrders.AsNoTracking()
            .Where(p => p.SupplierId == supplierId &&
                p.SupplierResponseStatus == "Confirmed" &&
                p.Status != PurchaseOrderStatus.Draft &&
                p.Status != PurchaseOrderStatus.Cancelled)
            .OrderByDescending(p => p.OrderDate)
            .Select(p => new { p.PurchaseOrderId, p.PoNumber })
            .ToListAsync();

        ViewBag.PurchaseOrders = new SelectList(orders, "PurchaseOrderId", "PoNumber");
    }
}
