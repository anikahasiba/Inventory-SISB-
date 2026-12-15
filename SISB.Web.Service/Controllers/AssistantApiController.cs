using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using SISB.Web.Service.Services;

namespace SISB.Web.Service.Controllers;

[ApiController]
[Route("api/assistant")]
public sealed class AssistantApiController : ControllerBase
{
    private readonly IInventoryAssistantEngine _assistant;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AssistantApiController> _logger;

    public AssistantApiController(
        IInventoryAssistantEngine assistant,
        IConfiguration configuration,
        ILogger<AssistantApiController> logger)
    {
        _assistant = assistant;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpPost("ask")]
    [ProducesResponseType(typeof(AssistantApiResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Ask(
        [FromBody] AssistantApiRequest? request,
        CancellationToken cancellationToken)
    {
        var expectedKey = _configuration["AssistantApi:InternalApiKey"];
        var suppliedKey = Request.Headers["X-SISB-Internal-Key"].ToString();

        if (string.IsNullOrWhiteSpace(expectedKey) || expectedKey.Length < 32 ||
            string.IsNullOrWhiteSpace(suppliedKey))
        {
            return Unauthorized(new { error = "Assistant API authentication is not configured." });
        }

        var expectedBytes = Encoding.UTF8.GetBytes(expectedKey);
        var suppliedBytes = Encoding.UTF8.GetBytes(suppliedKey);

        if (expectedBytes.Length != suppliedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes))
        {
            return Unauthorized(new { error = "Invalid service credentials." });
        }

        if (request == null || string.IsNullOrWhiteSpace(request.Question))
            return BadRequest(new { error = "Please provide a question." });

        var question = request.Question.Trim();
        if (question.Length > 500)
            return BadRequest(new { error = "Question must be 500 characters or fewer." });

        try
        {
            var answer = await _assistant.AskAsync(question, cancellationToken);
            return Ok(new AssistantApiResponse(answer, DateTime.UtcNow));
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Gemini assistant configuration error.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "Gemini API is not configured on SISB.Web.Service. Set Gemini:ApiKey in User Secrets." });
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Gemini request failed.");
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "The Gemini service could not complete the request. Check the Service log for details." });
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Gemini request timed out.");
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { error = "The Gemini request timed out. Please try again." });
        }
    }
}

public sealed record AssistantApiRequest(string Question);
public sealed record AssistantApiResponse(string Answer, DateTime CreatedAtUtc);
