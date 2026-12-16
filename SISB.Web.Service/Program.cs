using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using SISB.Entities.Forecasting;
using SISB.Facade;
using SISB.Facade.Implementation;
using SISB.Facade.Interface;
using SISB.Web.Service.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddAuthorization();

var assistantSettingsDirectory = builder.Configuration["AssistantApi:SettingsDirectory"];
if (string.IsNullOrWhiteSpace(assistantSettingsDirectory))
{
    var localDataDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    assistantSettingsDirectory = string.IsNullOrWhiteSpace(localDataDirectory)
        ? Path.Combine(builder.Environment.ContentRootPath, "App_Data")
        : Path.Combine(localDataDirectory, "SISB", "WebService");
}
else if (!Path.IsPathRooted(assistantSettingsDirectory))
{
    assistantSettingsDirectory = Path.GetFullPath(
        Path.Combine(builder.Environment.ContentRootPath, assistantSettingsDirectory));
}

Directory.CreateDirectory(assistantSettingsDirectory);
var assistantKeyDirectory = Path.Combine(assistantSettingsDirectory, "DataProtectionKeys");
Directory.CreateDirectory(assistantKeyDirectory);

var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("SISB.Web.Service")
    .PersistKeysToFileSystem(new DirectoryInfo(assistantKeyDirectory));

// The key ring is protected with the current Windows user account on Windows.
// Keep the same Windows account and key directory when restarting the service.
if (OperatingSystem.IsWindows())
    dataProtection.ProtectKeysWithDpapi();

builder.Services.AddSingleton<IAssistantSettingsStore>(serviceProvider =>
    new JsonAssistantSettingsStore(
        Path.Combine(assistantSettingsDirectory, "assistant-provider-settings.json"),
        serviceProvider.GetRequiredService<IDataProtectionProvider>()));

// Registers ApplicationDbContext and the existing SISB repositories/facades.
// The Smart Reorder background worker remains hosted by this same process.
builder.Services.AddSmartStockFacade(builder.Configuration);

builder.Services.Configure<DemandForecastOptions>(
    builder.Configuration.GetSection("DemandForecasting"));

builder.Services.AddHttpClient<ISisbMlClient, SisbMlClient>((serviceProvider, client) =>
{
    var options = serviceProvider.GetRequiredService<IOptions<DemandForecastOptions>>().Value;
    if (!Uri.TryCreate(options.ApiBaseUrl, UriKind.Absolute, out var baseAddress))
        throw new InvalidOperationException("DemandForecasting:ApiBaseUrl must be an absolute URL.");

    client.BaseAddress = baseAddress;
    client.Timeout = TimeSpan.FromSeconds(120);
});

// Gemini reads a fresh, read-only database snapshot for each assistant question.
builder.Services.AddHttpClient<IInventoryAssistantEngine, GeminiInventoryAssistant>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(90);
});

builder.Services.AddHostedService<SmartReorderBackgroundService>();
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHttpsRedirection();
}

// The assistant endpoint is protected by the private shared service key.
// Do not expose that key to browser JavaScript.
app.UseAuthorization();
app.MapControllers();

app.Run();
