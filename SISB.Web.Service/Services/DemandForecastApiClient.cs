using System.Net.Http.Json;
using System.Text.Json;

namespace SISB.Web.Service.Services;

public interface IDemandForecastApiClient
{
    Task<JsonElement> ForecastAsync(
        int productId,
        CancellationToken cancellationToken = default);
}

public sealed class DemandForecastApiClient : IDemandForecastApiClient
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;

    public DemandForecastApiClient(
        HttpClient httpClient,
        IConfiguration configuration)
    {
        _httpClient = httpClient;
        _configuration = configuration;
    }

    public async Task<JsonElement> ForecastAsync(
        int productId,
        CancellationToken cancellationToken = default)
    {
        if (productId <= 0)
            throw new ArgumentOutOfRangeException(nameof(productId));

        var baseUrl = _configuration["ForecastApi:BaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new InvalidOperationException(
                "ForecastApi:BaseUrl is not configured in SISB.Web.Service.");

        var apiKey = _configuration["ForecastApi:InternalApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException(
                "ForecastApi:InternalApiKey is not configured in SISB.Web.Service.");

        var endpoint = new Uri(
            new Uri(baseUrl.TrimEnd('/') + "/"),
            $"api/forecast/products/{productId}");

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Add("X-SISB-ML-KEY", apiKey);
        request.Content = JsonContent.Create(new { horizon_days = 7 });

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"FastAPI demand forecast returned HTTP {(int)response.StatusCode}: {body}",
                null,
                response.StatusCode);
        }

        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }
}
