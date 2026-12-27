using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Facade.Interface;

namespace SISB.Web.UI.Controllers
{
    [AllowAnonymous]
    public sealed class SslCommerzController : Controller
    {
        private readonly ISslCommerzPaymentService _paymentService;
        private readonly ILogger<SslCommerzController> _logger;

        public SslCommerzController(
            ISslCommerzPaymentService paymentService,
            ILogger<SslCommerzController> logger)
        {
            _paymentService = paymentService;
            _logger = logger;
        }

        [AcceptVerbs("GET", "POST")]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> Success(
            [FromQuery] string? tran_id,
            [FromQuery] string? val_id,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(tran_id) || string.IsNullOrWhiteSpace(val_id))
                return BadRequest("Missing SSLCOMMERZ transaction validation details.");

            try
            {
                var completed = await _paymentService.CompleteAsync(tran_id, val_id, cancellationToken);
                if (!completed)
                {
                    TempData["ErrorMessage"] = "Payment could not be verified. The sale was not confirmed.";
                    return RedirectToAction("Index", "Sales");
                }

                TempData["SuccessMessage"] = "SSLCOMMERZ payment verified. Sale confirmed and stock updated.";
                return RedirectToAction("Index", "Sales");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "SSLCOMMERZ success callback processing failed for {TransactionId}", tran_id);
                TempData["ErrorMessage"] = "Payment verification requires attention. Please contact the system Owner.";
                return RedirectToAction("Index", "Sales");
            }
        }

        [AcceptVerbs("GET", "POST")]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> Failure(
            [FromQuery] string? tran_id,
            CancellationToken cancellationToken)
        {
            if (!string.IsNullOrWhiteSpace(tran_id))
                await _paymentService.MarkFailedAsync(tran_id, "FAILED", cancellationToken);

            TempData["ErrorMessage"] = "SSLCOMMERZ payment failed. No stock was deducted.";
            return RedirectToAction("Index", "Sales");
        }

        [AcceptVerbs("GET", "POST")]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> Cancel(
            [FromQuery] string? tran_id,
            CancellationToken cancellationToken)
        {
            if (!string.IsNullOrWhiteSpace(tran_id))
                await _paymentService.MarkFailedAsync(tran_id, "CANCELLED", cancellationToken);

            TempData["ErrorMessage"] = "Payment was cancelled. No stock was deducted.";
            return RedirectToAction("Index", "Sales");
        }

        [HttpPost]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> Ipn(
            [FromForm] string? tran_id,
            [FromForm] string? val_id,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(tran_id) || string.IsNullOrWhiteSpace(val_id))
                return BadRequest();

            try
            {
                var completed = await _paymentService.CompleteAsync(tran_id, val_id, cancellationToken);
                return completed ? Ok() : BadRequest();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "SSLCOMMERZ IPN processing failed for {TransactionId}", tran_id);
                return StatusCode(StatusCodes.Status500InternalServerError);
            }
        }
    }
}