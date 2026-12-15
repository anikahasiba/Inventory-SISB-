using Microsoft.Extensions.Options;
using SISB.Entities.Forecasting;
using SISB.Facade;
using SISB.Facade.Implementation;
using SISB.Facade.Interface;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddAuthorization();
builder.Services.AddOpenApi();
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

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();
