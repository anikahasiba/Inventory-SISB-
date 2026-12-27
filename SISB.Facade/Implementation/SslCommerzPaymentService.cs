using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public sealed class SslCommerzPaymentService : ISslCommerzPaymentService
    {
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;
        private readonly ISaleFacade _saleFacade;
        private readonly ILogger<SslCommerzPaymentService> _logger;

        public SslCommerzPaymentService(
            HttpClient httpClient,
            IConfiguration configuration,
            ISaleFacade saleFacade,
            ILogger<SslCommerzPaymentService> logger)
        {
            _httpClient = httpClient;
            _configuration = configuration;
            _saleFacade = saleFacade;
            _logger = logger;
        }

        public async Task<string> InitiateAsync(
            Sale sale, Customer customer,
            string successUrl, string failUrl, string cancelUrl, string ipnUrl,
            CancellationToken cancellationToken = default)
        {
            var (baseUrl, storeId, storePassword) = GetSettings();
            if (customer == null ||
                string.IsNullOrWhiteSpace(customer.Name) ||
                string.IsNullOrWhiteSpace(customer.Email) ||
                string.IsNullOrWhiteSpace(customer.Phone))
                throw new InvalidOperationException(
                    "Select a customer with a name, email address and phone number for SSLCOMMERZ payment.");

            if (sale.Total < 10m || sale.Total > 500000m)
                throw new InvalidOperationException("SSLCOMMERZ Sandbox supports POS payments from ৳10.00 to ৳500,000.00.");

            // SSLCOMMERZ tran_id is limited to 30 characters.
            sale.SslCommerzTranId = "SISB-" + Guid.NewGuid().ToString("N")[..24];
            sale.SslCommerzPaymentStatus = "PENDING";
            sale.PaymentMethod = PaymentMethod.SslCommerz;
            sale.PaidAmount = 0m;
            sale.Status = SaleStatus.Draft;

            await _saleFacade.AddPendingOnlineSaleAsync(sale);

            var fields = new Dictionary<string, string>
            {
                ["store_id"] = storeId,
                ["store_passwd"] = storePassword,
                ["total_amount"] = sale.Total.ToString("0.00", CultureInfo.InvariantCulture),
                ["currency"] = "BDT",
                ["tran_id"] = sale.SslCommerzTranId!,
                ["success_url"] = successUrl,
                ["fail_url"] = failUrl,
                ["cancel_url"] = cancelUrl,
                ["ipn_url"] = ipnUrl,
                ["cus_name"] = EnsureMaxLength(customer.Name, 50, "Customer name"),
                ["cus_email"] = EnsureMaxLength(customer.Email, 50, "Customer email"),
                ["cus_add1"] = EnsureMaxLength(
                    string.IsNullOrWhiteSpace(customer.Address) ? "Not provided" : customer.Address,
                    50,
                    "Customer address"),
                ["cus_city"] = "Dhaka",
                ["cus_postcode"] = "1000",
                ["cus_country"] = "Bangladesh",
                ["cus_phone"] = EnsureMaxLength(customer.Phone, 20, "Customer phone"),
                ["shipping_method"] = "NO",
                ["product_name"] = "POS Sale " + sale.InvoiceNo,
                ["product_category"] = "Inventory",
                ["product_profile"] = "general",
                ["num_of_item"] = sale.Items.Count.ToString(CultureInfo.InvariantCulture)
            };

            HttpResponseMessage response;
            string responseBody;
            try
            {
                response = await _httpClient.PostAsync(
                    $"{baseUrl}/gwprocess/v4/api.php",
                    new FormUrlEncodedContent(fields),
                    cancellationToken);
                responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            }
            catch
            {
                await _saleFacade.MarkOnlinePaymentFailedAsync(sale.SslCommerzTranId!, "INITIATION_FAILED");
                throw;
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning(
                        "SSLCOMMERZ initiation returned HTTP {HttpStatusCode} for transaction {TransactionId}.",
                        (int)response.StatusCode,
                        sale.SslCommerzTranId);
                    await _saleFacade.MarkOnlinePaymentFailedAsync(sale.SslCommerzTranId!, "INITIATION_FAILED");
                    throw new InvalidOperationException(
                        $"SSLCOMMERZ checkout request failed (HTTP {(int)response.StatusCode}). Check the application logs for details.");
                }
            }

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(responseBody);
            }
            catch (JsonException)
            {
                await _saleFacade.MarkOnlinePaymentFailedAsync(sale.SslCommerzTranId!, "INITIATION_FAILED");
                throw new InvalidOperationException("SSLCOMMERZ returned an unreadable checkout response.");
            }

            using (document)
            {
                var root = document.RootElement;
                var status = ReadString(root, "status");
                var failureReason = ReadString(root, "failedreason");
                var gatewayUrl = ReadString(root, "GatewayPageURL");

                if (!string.Equals(status, "SUCCESS", StringComparison.OrdinalIgnoreCase))
                {
                    var safeReason = SanitizeProviderReason(failureReason);
                    _logger.LogWarning(
                        "SSLCOMMERZ rejected payment initiation for transaction {TransactionId}. Status: {GatewayStatus}. Reason: {GatewayFailureReason}",
                        sale.SslCommerzTranId,
                        string.IsNullOrWhiteSpace(status) ? "(missing)" : status,
                        string.IsNullOrWhiteSpace(safeReason) ? "(not supplied)" : safeReason);

                    await _saleFacade.MarkOnlinePaymentFailedAsync(sale.SslCommerzTranId!, "INITIATION_FAILED");

                    var reasonMessage = string.IsNullOrWhiteSpace(safeReason)
                        ? "SSLCOMMERZ rejected the payment session without providing a reason. Verify the Sandbox Store ID, Store Password and required customer fields."
                        : $"SSLCOMMERZ rejected the payment session: {safeReason}";
                    throw new InvalidOperationException(reasonMessage);
                }

                if (string.IsNullOrWhiteSpace(gatewayUrl) ||
                    !Uri.TryCreate(gatewayUrl, UriKind.Absolute, out var uri) ||
                    uri.Scheme != Uri.UriSchemeHttps ||
                    !string.Equals(uri.Host, new Uri(baseUrl).Host, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogError(
                        "SSLCOMMERZ returned SUCCESS without an acceptable HTTPS GatewayPageURL for transaction {TransactionId}. URL present: {HasGatewayUrl}; URI scheme: {GatewayScheme}; URI host: {GatewayHost}.",
                        sale.SslCommerzTranId,
                        !string.IsNullOrWhiteSpace(gatewayUrl),
                        Uri.TryCreate(gatewayUrl, UriKind.Absolute, out var invalidUri) ? invalidUri.Scheme : "(invalid)",
                        Uri.TryCreate(gatewayUrl, UriKind.Absolute, out invalidUri) ? invalidUri.Host : "(invalid)");

                    await _saleFacade.MarkOnlinePaymentFailedAsync(sale.SslCommerzTranId!, "INITIATION_FAILED");
                    throw new InvalidOperationException(
                        "SSLCOMMERZ created a session but did not return an acceptable secure checkout URL. Please contact the system Owner.");
                }

                return uri.ToString();
            }
        }

        public async Task<bool> CompleteAsync(
            string tranId, string validationId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(tranId) || string.IsNullOrWhiteSpace(validationId))
                return false;

            var (baseUrl, storeId, storePassword) = GetSettings();
            var validationUrl = $"{baseUrl}/validator/api/validationserverAPI.php" +
                $"?val_id={Uri.EscapeDataString(validationId)}" +
                $"&store_id={Uri.EscapeDataString(storeId)}" +
                $"&store_passwd={Uri.EscapeDataString(storePassword)}&v=1&format=json";

            using var response = await _httpClient.GetAsync(validationUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return false;

            using var document = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(cancellationToken));
            var root = document.RootElement;

            var status = ReadString(root, "status");
            var validatedTranId = ReadString(root, "tran_id");
            var validatedValId = ReadString(root, "val_id");
            var currency = ReadString(root, "currency");
            var amountText = ReadString(root, "amount");
            var riskLevel = ReadString(root, "risk_level");

            if (!(string.Equals(status, "VALID", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(status, "VALIDATED", StringComparison.OrdinalIgnoreCase)) ||
                !string.Equals(validatedTranId, tranId, StringComparison.Ordinal) ||
                !string.Equals(validatedValId, validationId, StringComparison.Ordinal) ||
                !string.Equals(currency, "BDT", StringComparison.OrdinalIgnoreCase) ||
                riskLevel == "1" ||
                !decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var validatedAmount))
                return false;

            // The repository compares the validated amount against the persisted POS sale.
            // Pass only values returned by the validation API, never browser-supplied totals.
            var sale = await _saleFacade.GetSalesAsync();
            var pending = sale.FirstOrDefault(s => s.SslCommerzTranId == tranId);
            if (pending == null || pending.Total != validatedAmount)
                return false;

            return await _saleFacade.ConfirmOnlinePaymentAsync(
                tranId,
                validationId,
                ReadString(root, "bank_tran_id"),
                ReadString(root, "card_type"));
        }

        public Task MarkFailedAsync(
            string tranId, string status, CancellationToken cancellationToken = default)
        {
            var safeStatus = status is "CANCELLED" or "FAILED" ? status : "FAILED";
            return _saleFacade.MarkOnlinePaymentFailedAsync(tranId, safeStatus);
        }

        private (string BaseUrl, string StoreId, string StorePassword) GetSettings()
        {
            var baseUrl = (_configuration["SslCommerz:BaseUrl"] ?? "https://sandbox.sslcommerz.com").TrimEnd('/');
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException("SslCommerz:BaseUrl must be a valid HTTPS endpoint.");

            var storeId = _configuration["SslCommerz:StoreId"]?.Trim();
            var storePassword = _configuration["SslCommerz:StorePassword"]?.Trim();

            if (string.IsNullOrWhiteSpace(storeId) || string.IsNullOrWhiteSpace(storePassword))
                throw new InvalidOperationException(
                    "Configure SslCommerz:StoreId and SslCommerz:StorePassword using User Secrets or environment variables.");

            if (storeId.Length > 30 || storePassword.Length > 30)
                throw new InvalidOperationException(
                    "SSLCOMMERZ Store ID and Store Password must each be no longer than 30 characters. Use the Sandbox store credentials, not your developer dashboard login password.");

            return (baseUrl, storeId, storePassword);
        }

        private static string EnsureMaxLength(string value, int maxLength, string fieldName)
        {
            var normalized = value.Trim();
            if (normalized.Length > maxLength)
                throw new InvalidOperationException(
                    $"{fieldName} must not exceed {maxLength} characters for SSLCOMMERZ.");
            return normalized;
        }

        private static string SanitizeProviderReason(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            var safe = string.Join(" ", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return safe.Length <= 200 ? safe : safe[..200];
        }

        private static string ReadString(JsonElement element, string propertyName) =>
            element.TryGetProperty(propertyName, out var value) && value.ValueKind != JsonValueKind.Null
                ? value.ToString()
                : string.Empty;
    }
}