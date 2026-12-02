using System.Net.Http.Json;

namespace SISB.Web.UI.Services;

public interface IInventoryAssistantService
{
    Task<string> AskAsync(string question, CancellationToken cancellationToken = default);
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

    public async Task<string> AskAsync(string question, CancellationToken cancellationToken = default)
    {
        var apiKey = _configuration["AssistantApi:InternalApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("AssistantApi:InternalApiKey is not configured in SISB.Web.UI.");

        var endpoint = _configuration["AssistantApi:BaseUrl"];
        if (string.IsNullOrWhiteSpace(endpoint))
            throw new InvalidOperationException("AssistantApi:BaseUrl is not configured in SISB.Web.UI.");

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(endpoint.TrimEnd('/') + "/"), "api/assistant/ask"));
        request.Headers.Add("X-SISB-Internal-Key", apiKey);
        request.Content = JsonContent.Create(new { question });

        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            try
            {
                using var document = System.Text.Json.JsonDocument.Parse(body);
                if (document.RootElement.TryGetProperty("error", out var error))
                    throw new HttpRequestException(error.GetString() ?? "Assistant API request failed.", null, response.StatusCode);
            }
            catch (System.Text.Json.JsonException) { }

            throw new HttpRequestException($"Assistant API returned HTTP {(int)response.StatusCode}.", null, response.StatusCode);
        }

        using var result = System.Text.Json.JsonDocument.Parse(body);
        if (result.RootElement.TryGetProperty("answer", out var answer) &&
            answer.ValueKind == System.Text.Json.JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(answer.GetString()))
            return answer.GetString()!;

        throw new HttpRequestException("Assistant API returned an empty answer.");
    }
}
