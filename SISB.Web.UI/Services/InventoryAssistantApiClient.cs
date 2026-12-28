using System.Net.Http.Json;
using System.Text.Json;

namespace SISB.Web.UI.Services;

public interface IInventoryAssistantService
{
    Task<string> AskAsync(string question, IReadOnlyList<AssistantConversationTurn>? conversationHistory = null, CancellationToken cancellationToken = default);
    Task<AssistantProviderSettingsDto> GetProviderSettingsAsync(CancellationToken cancellationToken = default);
    Task UpdateProviderSettingsAsync(AssistantProviderSettingsUpdate request, CancellationToken cancellationToken = default);
    Task TestProviderConnectionAsync(AssistantProviderSettingsUpdate request, CancellationToken cancellationToken = default);
}

public sealed class InventoryAssistantApiClient : IInventoryAssistantService
{
    private readonly HttpClient _http;
    private readonly IConfiguration _configuration;

    public InventoryAssistantApiClient(HttpClient http, IConfiguration configuration)
    {
        _http = http;
        _configuration = configuration;
    }

    public async Task<string> AskAsync(
        string question,
        IReadOnlyList<AssistantConversationTurn>? conversationHistory = null,
        CancellationToken cancellationToken = default)
    {
        var internalKey = _configuration["AssistantApi:InternalApiKey"];
        if (string.IsNullOrWhiteSpace(internalKey) || internalKey.Length < 32)
            throw new InvalidOperationException(
                "AssistantApi:InternalApiKey is missing or too short in SISB.Web.UI User Secrets.");

        var endpoint = _configuration["AssistantApi:BaseUrl"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var baseUri))
            throw new InvalidOperationException(
                "AssistantApi:BaseUrl must be an absolute URL in SISB.Web.UI configuration.");

        var requestUri = new Uri(new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/"), "api/assistant/ask");

        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri);
        request.Headers.Add("X-SISB-Internal-Key", internalKey);
        request.Content = JsonContent.Create(new { question, history = conversationHistory ?? Array.Empty<AssistantConversationTurn>() });

        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorMessage = TryReadError(body);
            throw new HttpRequestException(
                errorMessage ?? $"Assistant API returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }

        using var document = JsonDocument.Parse(body);
        if (document.RootElement.TryGetProperty("answer", out var answer) &&
            answer.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(answer.GetString()))
        {
            return answer.GetString()!;
        }

        throw new HttpRequestException("Assistant API returned an empty answer.");
    }

    public async Task<AssistantProviderSettingsDto> GetProviderSettingsAsync(
        CancellationToken cancellationToken = default)
    {
        var internalKey = GetInternalApiKey();
        using var request = new HttpRequestMessage(HttpMethod.Get, BuildAssistantUri("api/assistant/settings"));
        request.Headers.Add("X-SISB-Internal-Key", internalKey);

        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                TryReadError(body) ?? $"Assistant settings API returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }

        return JsonSerializer.Deserialize<AssistantProviderSettingsDto>(
            body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new HttpRequestException("Assistant settings API returned an empty response.");
    }

    public async Task UpdateProviderSettingsAsync(
        AssistantProviderSettingsUpdate settings,
        CancellationToken cancellationToken = default)
    {
        var internalKey = GetInternalApiKey();
        using var request = new HttpRequestMessage(HttpMethod.Put, BuildAssistantUri("api/assistant/settings"));
        request.Headers.Add("X-SISB-Internal-Key", internalKey);
        request.Content = JsonContent.Create(settings);

        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                TryReadError(body) ?? $"Assistant settings API returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }
    }

    public async Task TestProviderConnectionAsync(
        AssistantProviderSettingsUpdate settings,
        CancellationToken cancellationToken = default)
    {
        var internalKey = GetInternalApiKey();
        using var request = new HttpRequestMessage(HttpMethod.Post, BuildAssistantUri("api/assistant/test-connection"));
        request.Headers.Add("X-SISB-Internal-Key", internalKey);
        request.Content = JsonContent.Create(settings);

        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                TryReadError(body) ?? $"Assistant connection test returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }
    }

    private string GetInternalApiKey()
    {
        var internalKey = _configuration["AssistantApi:InternalApiKey"];
        if (string.IsNullOrWhiteSpace(internalKey) || internalKey.Length < 32)
            throw new InvalidOperationException(
                "AssistantApi:InternalApiKey is missing or too short in SISB.Web.UI User Secrets.");

        return internalKey;
    }

    private Uri BuildAssistantUri(string relativePath)
    {
        var endpoint = _configuration["AssistantApi:BaseUrl"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var baseUri))
            throw new InvalidOperationException(
                "AssistantApi:BaseUrl must be an absolute URL in SISB.Web.UI configuration.");

        return new Uri(new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/"), relativePath);
    }

    private static string? TryReadError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error))
                return error.GetString();
        }
        catch (JsonException)
        {
            // Use a generic status message for non-JSON responses.
        }

        return null;
    }
}

public sealed record AssistantProviderSettingsDto(
    string Provider,
    string BaseUrl,
    string Model,
    bool IsEnabled,
    bool HasApiKey,
    DateTime? UpdatedAtUtc);

public sealed record AssistantProviderSettingsUpdate(
    string Provider,
    string BaseUrl,
    string Model,
    bool IsEnabled,
    string? ApiKey);

public sealed record AssistantConversationTurn(string Role, string Content);
