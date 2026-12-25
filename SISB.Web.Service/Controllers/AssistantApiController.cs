using System.Security.Cryptography;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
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
    private readonly IHttpClientFactory _httpClientFactory;

    public AssistantApiController(
        IInventoryAssistantEngine assistant,
        IConfiguration configuration,
        ILogger<AssistantApiController> logger,
        IAssistantSettingsStore settingsStore,
        IHttpClientFactory httpClientFactory)
    {
        _assistant = assistant;
        _configuration = configuration;
        _logger = logger;
        _settingsStore = settingsStore;
        _httpClientFactory = httpClientFactory;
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

    [HttpPost("test-connection")]
    public async Task<IActionResult> TestConnection(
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
            return BadRequest(new { error = "Check the provider, model and HTTPS base URL before testing the connection." });
        }

        var current = await _settingsStore.GetAsync(cancellationToken);
        var sameProvider = string.Equals(current.Provider, request.Provider, StringComparison.Ordinal);
        var apiKey = !string.IsNullOrWhiteSpace(request.ApiKey)
            ? request.ApiKey.Trim()
            : sameProvider ? current.ApiKey : null;

        // Match the save endpoint: a provider change requires the new provider's key.
        // For an unchanged Gemini provider, allow the existing application-secret fallback.
        if (string.IsNullOrWhiteSpace(apiKey) && sameProvider && request.Provider == "Gemini")
            apiKey = _configuration["Gemini:ApiKey"];

        if (string.IsNullOrWhiteSpace(apiKey))
            return BadRequest(new { error = "Enter an API key before testing this provider." });

        try
        {
            using var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(25);

            using var providerRequest = new HttpRequestMessage();
            var baseUri = new Uri(request.BaseUrl.TrimEnd('/') + "/");

            if (request.Provider == "Gemini")
            {
                var modelId = request.Model.Trim();
                const string modelsPrefix = "models/";
                if (modelId.StartsWith(modelsPrefix, StringComparison.OrdinalIgnoreCase))
                    modelId = modelId[modelsPrefix.Length..];
                if (string.IsNullOrWhiteSpace(modelId) || modelId.Contains('/'))
                    return BadRequest(new { error = "Use a Gemini model ID such as gemini-4-hydrogen or models/gemini-4-hydrogen." });

                providerRequest.Method = HttpMethod.Post;
                providerRequest.RequestUri = new Uri(baseUri,
                    $"v1beta/models/{Uri.EscapeDataString(modelId)}:generateContent");
                providerRequest.Headers.Add("x-goog-api-key", apiKey);
                providerRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                providerRequest.Content = new StringContent(
                    JsonSerializer.Serialize(new
                    {
                        contents = new[]
                        {
                            new { parts = new[] { new { text = "Reply with SISB_CONNECTION_OK." } } }
                        },
                        generationConfig = new { maxOutputTokens = 16 }
                    }),
                    Encoding.UTF8,
                    "application/json");
            }
            else
            {
                providerRequest.Method = HttpMethod.Post;
                providerRequest.RequestUri = new Uri(baseUri, "chat/completions");
                providerRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                providerRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                providerRequest.Content = new StringContent(
                    JsonSerializer.Serialize(new
                    {
                        model = request.Model.Trim(),
                        messages = new[] { new { role = "user", content = "Reply with SISB_CONNECTION_OK." } },
                        max_completion_tokens = 16
                    }),
                    Encoding.UTF8,
                    "application/json");
            }

            using var response = await client.SendAsync(providerRequest,
                HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var detail = TryReadApiError(responseBody);
                _logger.LogWarning("AI provider connection test failed with HTTP {StatusCode}.", (int)response.StatusCode);
                return StatusCode(StatusCodes.Status502BadGateway, new
                {
                    error = string.IsNullOrWhiteSpace(detail)
                        ? $"{request.Provider} returned HTTP {(int)response.StatusCode}. Check the API key, model name and provider quota."
                        : $"{request.Provider} connection failed: {detail}"
                });
            }

            return Ok(new { success = true, message = $"{request.Provider} connection successful." });
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { error = "The provider connection test timed out. Please try again." });
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "AI provider connection test could not reach the provider.");
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "Could not reach the AI provider. Check the API base URL and network connection." });
        }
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

            var statusCode = ex.StatusCode switch
            {
                HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable =>
                    StatusCodes.Status503ServiceUnavailable,
                HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout =>
                    StatusCodes.Status504GatewayTimeout,
                _ => StatusCodes.Status502BadGateway
            };

            var message = ex.StatusCode switch
            {
                HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable =>
                    "Google Gemini is temporarily busy. SISB retried the request, but the provider is still unavailable. Please try again shortly.",
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                    "Google Gemini rejected the API key. Check the key configured in Settings.",
                HttpStatusCode.NotFound =>
                    $"The configured Gemini model or endpoint was not found. Check the model ID in Settings. Provider detail: {ex.Message}",
                _ => $"The AI provider request failed after automatic retry attempts. Provider detail: {ex.Message}"
            };

            return StatusCode(statusCode, new { error = message });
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

    private static string? TryReadApiError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error))
            {
                if (error.ValueKind == JsonValueKind.String)
                    return error.GetString();
                if (error.ValueKind == JsonValueKind.Object &&
                    error.TryGetProperty("message", out var message))
                    return message.GetString();
            }
        }
        catch (JsonException)
        {
            // Do not expose raw provider responses in the admin UI.
        }

        return null;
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
