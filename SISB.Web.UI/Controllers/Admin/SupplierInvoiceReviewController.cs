using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers.Admin;

[Authorize(Roles = "Owner,Manager")]
public sealed class SupplierInvoiceReviewController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _environment;

    public SupplierInvoiceReviewController(ApplicationDbContext db, IWebHostEnvironment environment)
    {
        _db = db;
        _environment = environment;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var invoices = await _db.SupplierInvoices.AsNoTracking()
            .Include(i => i.Supplier)
            .Include(i => i.PurchaseOrder)
            .OrderByDescending(i => i.SubmittedAt)
            .ToListAsync();
        return View(invoices);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(int id, string decision, string? reason)
    {
        var invoice = await _db.SupplierInvoices
            .FirstOrDefaultAsync(i => i.SupplierInvoiceId == id);
        if (invoice == null)
            return NotFound();

        if (invoice.Status != "Submitted" && invoice.Status != "Under Review")
        {
            TempData["Error"] = "This invoice has already been reviewed.";
            return RedirectToAction(nameof(Index));
        }

        decision = (decision ?? string.Empty).Trim();
        reason = (reason ?? string.Empty).Trim();
        if (decision is not ("Approved" or "Rejected") ||
            (decision == "Rejected" && string.IsNullOrWhiteSpace(reason)))
        {
            TempData["Error"] = "Choose a valid decision. A rejection reason is required.";
            return RedirectToAction(nameof(Index));
        }

        invoice.Status = decision;
        invoice.RejectionReason = decision == "Rejected" ? reason : null;
        invoice.ReviewedBy = User.FindFirstValue(ClaimTypes.NameIdentifier);
        invoice.ReviewedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Supplier invoice {invoice.InvoiceNumber} marked {decision.ToLowerInvariant()}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Download(int id)
    {
        var invoice = await _db.SupplierInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.SupplierInvoiceId == id);
        if (invoice?.DocumentPath == null)
            return NotFound();

        var fullPath = Path.Combine(_environment.ContentRootPath, "App_Data", "SupplierInvoices",
            Path.GetFileName(invoice.DocumentPath));
        if (!System.IO.File.Exists(fullPath))
            return NotFound();

        var extension = Path.GetExtension(fullPath).ToLowerInvariant();
        var contentType = extension switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };
        return PhysicalFile(fullPath, contentType,
            $"Invoice-{invoice.InvoiceNumber}{extension}");
    }
}
