using SISB.Web.Service.Services;
using SISB.Facade.Interface;
using SISB.Facade.Implementation;
using SISB.Facade;
using SISB.Entities.Forecasting;
using Microsoft.Extensions.Options;
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddAuthorization();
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

builder.Services.AddHostedService<SmartReorderBackgroundService>();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
