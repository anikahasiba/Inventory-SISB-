using System.Net.Http.Json;
using System.Text.Json;
using SISB.Entities.Forecasting;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public sealed class SisbMlClient : ISisbMlClient
    {
        private static readonly JsonSerializerOptions SnakeCaseJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            PropertyNameCaseInsensitive = true
        };
        private readonly HttpClient _httpClient;

        public SisbMlClient(HttpClient httpClient) => _httpClient = httpClient;

        public async Task<MlForecastResponse> ForecastAsync(
            MlForecastRequest request,
            CancellationToken cancellationToken = default)
        {
            using var response = await _httpClient.PostAsJsonAsync(
                "api/v1/forecast", request, SnakeCaseJson, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                throw new HttpRequestException(
                    $"SISB ML API returned {(int)response.StatusCode}: {errorBody}",
                    null,
                    response.StatusCode);
            }

            var forecast = await response.Content.ReadFromJsonAsync<MlForecastResponse>(
                SnakeCaseJson, cancellationToken);

            return forecast ?? throw new InvalidOperationException(
                "SISB ML API returned an empty forecast response.");
        }
    }
}
