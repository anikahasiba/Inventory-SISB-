using Microsoft.AspNetCore.Mvc;
using SISB.Web.Service.Services;
using System.Security.Cryptography;
using System.Text;

namespace SISB.Web.Service.Controllers;

[ApiController]
[Route("api/forecast")]
public sealed class ForecastApiController : ControllerBase
{
    private readonly IDemandForecastApiClient _forecastClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ForecastApiController> _logger;

    public ForecastApiController(
        IDemandForecastApiClient forecastClient,
        IConfiguration configuration,
        ILogger<ForecastApiController> logger)
    {
        _forecastClient = forecastClient;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpPost("products/{productId:int}/demand")]
    public async Task<IActionResult> ForecastProduct(
        int productId,
        CancellationToken cancellationToken)
    {
        if (!HasValidInternalKey())
            return Unauthorized(new { error = "Invalid or missing SISB internal API credentials." });

        if (productId <= 0)
            return BadRequest(new { error = "A valid product ID is required." });

        try
        {
            var result = await _forecastClient.ForecastAsync(productId, cancellationToken);
            return Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Demand forecasting configuration is incomplete.");
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { error = ex.Message });
        }
        catch (HttpRequestException ex) when (ex.StatusCode.HasValue)
        {
            _logger.LogWarning(
                ex,
                "FastAPI returned HTTP {StatusCode} for product {ProductId}.",
                (int)ex.StatusCode.Value,
                productId);

            return StatusCode(
                (int)ex.StatusCode.Value,
                new { error = ex.Message });
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Could not reach the SISB ML service.");
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { error = "The demand forecasting service could not be reached." });
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(
                StatusCodes.Status504GatewayTimeout,
                new { error = "The demand forecasting request timed out." });
        }
    }

    private bool HasValidInternalKey()
    {
        var expectedKey = _configuration["AssistantApi:InternalApiKey"];
        var suppliedKey = Request.Headers["X-SISB-Internal-Key"].ToString();

        if (string.IsNullOrWhiteSpace(expectedKey) || string.IsNullOrWhiteSpace(suppliedKey))
            return false;

        var expectedBytes = Encoding.UTF8.GetBytes(expectedKey);
        var suppliedBytes = Encoding.UTF8.GetBytes(suppliedKey);

        return expectedBytes.Length == suppliedBytes.Length &&
            CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
    }
}
