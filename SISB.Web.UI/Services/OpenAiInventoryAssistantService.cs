using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SISB.Web.UI.Services;

public interface IInventoryAssistantService
{
    Task<string> AskAsync(string question, CancellationToken cancellationToken = default);
}

public sealed class OpenAiInventoryAssistantService : IInventoryAssistantService
{
    private readonly HttpClient _http;
    private readonly ApplicationDbContext _db;
    private readonly IConfiguration _configuration;

    public OpenAiInventoryAssistantService(HttpClient http, ApplicationDbContext db, IConfiguration configuration)
    {
        _http = http;
        _db = db;
        _configuration = configuration;
    }

    public async Task<string> AskAsync(string question, CancellationToken cancellationToken = default)
    {
        var apiKey = _configuration["OpenAI:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("OpenAI API key is missing.");

        var model = _configuration["OpenAI:Model"];
        if (string.IsNullOrWhiteSpace(model)) model = "gpt-4.1-mini";

        var inventoryContext = await BuildInventoryContextAsync(cancellationToken);
        var instructions = """
            You are the read-only AI inventory and business assistant for SISB (SmartStock Inventory Management System).
            Answer in the same language as the user (English or Bangla). Be concise, practical and professional.
            Use ONLY the supplied SISB database snapshot for business facts. Never invent quantities, prices, dates,
            suppliers, sales, profit or forecasts. If the snapshot does not contain enough information, say so clearly.
            Explain calculations and date ranges. Currency is Bangladeshi Taka (৳). Do not claim to have changed,
            created, approved, deleted or ordered anything. You are read-only and may only explain data.
            Profit estimate = sum((sale item unit price - sale item recorded unit cost) * quantity - item discount)
            for the supplied recent sales records; explain it is an estimate and excludes overheads and other costs.
            """;

        var payload = new
        {
            model,
            instructions = instructions + "\\n\\nCURRENT SISB DATA SNAPSHOT:\\n" + inventoryContext,
            input = question,
            max_output_tokens = 900
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/responses");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var detail = TryReadApiError(body);
            throw new HttpRequestException($"OpenAI returned {(int)response.StatusCode}: {detail}");
        }

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        if (root.TryGetProperty("output_text", out var outputText) && outputText.ValueKind == JsonValueKind.String)
        {
            var text = outputText.GetString();
            if (!string.IsNullOrWhiteSpace(text)) return text.Trim();
        }

        var parts = new List<string>();
        if (root.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in output.EnumerateArray())
            {
                if (!item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) continue;
                foreach (var part in content.EnumerateArray())
                    if (part.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                        parts.Add(text.GetString() ?? string.Empty);
            }
        }

        var answer = string.Join("\\n", parts).Trim();
        return string.IsNullOrWhiteSpace(answer)
            ? "I couldn't generate an answer from the available SISB data. Please try rephrasing your question."
            : answer;
    }

    private async Task<string> BuildInventoryContextAsync(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var since = now.AddDays(-30);

        var products = await _db.Products.AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.StockCount)
            .Select(p => new
            {
                p.Name, p.SKU, p.StockCount, p.Unit, p.PurchasePrice, p.SellingPrice,
                p.WAC, p.ReorderLevel, Supplier = p.PreferredSupplier == null ? null : p.PreferredSupplier.Name
            })
            .Take(150)
            .ToListAsync(cancellationToken);

        var sales = await _db.Sales.AsNoTracking()
            .Where(s => s.SaleDate >= since && s.SaleDate <= now)
            .OrderByDescending(s => s.SaleDate)
            .Select(s => new
            {
                s.SaleDate, s.InvoiceNo, s.Total,
                Items = s.Items.Select(i => new { Product = i.Product.Name, i.Quantity, i.UnitPrice, i.UnitCost, i.Discount })
            })
            .Take(300)
            .ToListAsync(cancellationToken);

        var suppliers = await _db.Suppliers.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderByDescending(s => s.Balance)
            .Select(s => new { s.Name, s.Balance, s.LeadTimeDays })
            .Take(50)
            .ToListAsync(cancellationToken);

        var reorder = await _db.ReorderSuggestions.AsNoTracking()
            .Where(r => r.Status == ReorderSuggestionStatus.Open)
            .OrderBy(r => r.DaysOfStockLeft)
            .Select(r => new
            {
                Product = r.Product.Name, r.SuggestedQty, r.DaysOfStockLeft,
                Supplier = r.Supplier == null ? null : r.Supplier.Name, r.GeneratedAt
            })
            .Take(50)
            .ToListAsync(cancellationToken);

        var salesTotal = sales.Sum(s => s.Total);
        var estimatedProfit = sales.SelectMany(s => s.Items)
            .Sum(i => ((i.UnitPrice - i.UnitCost) * i.Quantity) - i.Discount);

        var snapshot = new
        {
            GeneratedAtUtc = now.ToString("O", CultureInfo.InvariantCulture),
            SalesPeriod = $"Last 30 days from {since:yyyy-MM-dd} through {now:yyyy-MM-dd} UTC",
            ActiveProductCount = products.Count,
            LowStockProducts = products.Where(p => p.StockCount <= p.ReorderLevel)
                .Select(p => new { p.Name, p.SKU, p.StockCount, p.Unit, p.ReorderLevel, p.Supplier }).ToList(),
            Products = products,
            SalesRecordCount = sales.Count,
            SalesTotalLast30Days = salesTotal,
            EstimatedGrossProfitLast30Days = estimatedProfit,
            Sales = sales,
            ActiveSuppliers = suppliers,
            OpenReorderSuggestions = reorder
        };

        return JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true });
    }

    private static string TryReadApiError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var error) &&
                error.TryGetProperty("message", out var message))
                return message.GetString() ?? "Unknown API error";
        }
        catch (JsonException) { }
        return "Unknown API error";
    }
}
