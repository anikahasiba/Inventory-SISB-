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
    private readonly IAssistantSettingsStore _settingsStore;

    public AssistantApiController(
        IInventoryAssistantEngine assistant,
        IConfiguration configuration,
        ILogger<AssistantApiController> logger,
        IAssistantSettingsStore settingsStore)
    {
        _assistant = assistant;
        _configuration = configuration;
        _logger = logger;
        _settingsStore = settingsStore;
    }

    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings(CancellationToken cancellationToken)
    {
        if (!HasValidInternalKey())
            return Unauthorized(new { error = "Invalid or missing service credentials." });

        var settings = await _settingsStore.GetAsync(cancellationToken);
        var hasApiKey = settings.HasApiKey ||
            (settings.Provider == "Gemini" &&
             !string.IsNullOrWhiteSpace(_configuration["Gemini:ApiKey"]));

        return Ok(new
        {
            provider = settings.Provider,
            baseUrl = settings.BaseUrl,
            model = settings.Model,
            isEnabled = settings.IsEnabled,
            hasApiKey,
            updatedAtUtc = settings.UpdatedAtUtc
        });
    }

    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSettings(
        [FromBody] AssistantProviderSettingsRequest? request,
        CancellationToken cancellationToken)
    {
        if (!HasValidInternalKey())
            return Unauthorized(new { error = "Invalid or missing service credentials." });

        if (request == null ||
            (request.Provider != "Gemini" && request.Provider != "OpenAICompatible") ||
            string.IsNullOrWhiteSpace(request.BaseUrl) ||
            request.BaseUrl.Length > 500 ||
            string.IsNullOrWhiteSpace(request.Model) ||
            request.Model.Length > 150 ||
            (request.ApiKey?.Length ?? 0) > 2048 ||
            !IsSafeProviderBaseUrl(request.BaseUrl))
        {
            return BadRequest(new { error = "Check the provider, model and HTTPS base URL. The API key must be 2,048 characters or fewer." });
        }

        var current = await _settingsStore.GetAsync(cancellationToken);
        var providerChanged = !string.Equals(
            current.Provider, request.Provider, StringComparison.Ordinal);

        if (providerChanged && string.IsNullOrWhiteSpace(request.ApiKey))
        {
            return BadRequest(new { error = "Enter the API key for the newly selected provider." });
        }

        var willHaveApiKey = !string.IsNullOrWhiteSpace(request.ApiKey) ||
            (!providerChanged && current.HasApiKey) ||
            (!providerChanged && request.Provider == "Gemini" &&
             !string.IsNullOrWhiteSpace(_configuration["Gemini:ApiKey"]));

        if (request.IsEnabled && !willHaveApiKey)
            return BadRequest(new { error = "Enter an API key before enabling the assistant." });

        await _settingsStore.SaveAsync(
            new AssistantSettingsUpdate(
                request.Provider,
                request.BaseUrl,
                request.Model,
                request.IsEnabled,
                request.ApiKey),
            cancellationToken);

        return NoContent();
    }

    [HttpPost("ask")]
    [ProducesResponseType(typeof(AssistantApiResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Ask(
        [FromBody] AssistantApiRequest? request,
        CancellationToken cancellationToken)
    {
        if (!HasValidInternalKey())
            return Unauthorized(new { error = "Invalid or missing service credentials." });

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
            _logger.LogError(ex, "AI assistant configuration error.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "The AI provider is not configured. Open Settings and configure the provider and API key." });
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Configured AI provider request failed.");
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "The configured AI provider could not complete the request. Check the Web Service log for details." });
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Configured AI provider request timed out.");
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { error = "The AI provider request timed out. Please try again." });
        }
    }

    private bool HasValidInternalKey()
    {
        var expectedKey = _configuration["AssistantApi:InternalApiKey"];
        var suppliedKey = Request.Headers["X-SISB-Internal-Key"].ToString();

        if (string.IsNullOrWhiteSpace(expectedKey) || expectedKey.Length < 32 ||
            string.IsNullOrWhiteSpace(suppliedKey))
            return false;

        var expectedBytes = Encoding.UTF8.GetBytes(expectedKey);
        var suppliedBytes = Encoding.UTF8.GetBytes(suppliedKey);

        return expectedBytes.Length == suppliedBytes.Length &&
            CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
    }

    private static bool IsSafeProviderBaseUrl(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
            return false;

        return uri.Scheme == Uri.UriSchemeHttps ||
            (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);
    }
}

public sealed record AssistantApiRequest(string Question);
public sealed record AssistantApiResponse(string Answer, DateTime CreatedAtUtc);
public sealed record AssistantProviderSettingsRequest(
    string Provider,
    string BaseUrl,
    string Model,
    bool IsEnabled,
    string? ApiKey);
