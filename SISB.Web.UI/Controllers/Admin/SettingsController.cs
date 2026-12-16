using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.Services;
using SISB.Web.UI.ViewModels.Assistant;

namespace SISB.Web.UI.Controllers.Admin;

[Authorize(Roles = "Owner")]
public sealed class SettingsController : Controller
{
    private readonly IInventoryAssistantService _assistant;
    private readonly IAuditLogFacade _auditLog;
    private readonly ILogger<SettingsController> _logger;

    public SettingsController(
        IInventoryAssistantService assistant,
        IAuditLogFacade auditLog,
        ILogger<SettingsController> logger)
    {
        _assistant = assistant;
        _auditLog = auditLog;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var model = new AssistantSettingsViewModel();

        try
        {
            var settings = await _assistant.GetProviderSettingsAsync(cancellationToken);
            model = Map(settings);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Could not load AI provider settings from SISB.Web.Service.");
            ViewData["AssistantSettingsError"] =
                "Could not connect to SISB.Web.Service. Start the service and check AssistantApi:BaseUrl and the internal API key.";
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateAssistant(
        [FromBody] AssistantSettingsViewModel? model,
        CancellationToken cancellationToken)
    {
        if (model == null || !TryValidateModel(model))
        {
            var validationMessage = ModelState.Values
                .SelectMany(value => value.Errors)
                .Select(error => error.ErrorMessage)
                .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));
            return BadRequest(new { error = validationMessage ?? "Check the provider, model, API URL and API key." });
        }

        AssistantProviderSettingsDto previous;
        try
        {
            previous = await _assistant.GetProviderSettingsAsync(cancellationToken);
            await _assistant.UpdateProviderSettingsAsync(
                new AssistantProviderSettingsUpdate(
                    model.Provider,
                    model.BaseUrl,
                    model.Model,
                    model.IsEnabled,
                    model.ApiKey),
                cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Could not update AI provider settings. ApiKeySupplied={ApiKeySupplied}",
                !string.IsNullOrWhiteSpace(model.ApiKey));
            var statusCode = ex is HttpRequestException httpException && httpException.StatusCode.HasValue
                ? (int)httpException.StatusCode.Value
                : StatusCodes.Status503ServiceUnavailable;
            return StatusCode(statusCode, new
            {
                error = ex.Message
            });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrWhiteSpace(userId))
        {
            try
            {
                await _auditLog.AddAuditLogAsync(new AuditLog
                {
                    UserId = userId,
                    Entity = "AI Assistant Settings",
                    Action = "Updated",
                    OldValue = $"Provider={previous.Provider}; Model={previous.Model}; Enabled={previous.IsEnabled}",
                    NewValue = $"Provider={model.Provider}; Model={model.Model}; Enabled={model.IsEnabled}; ApiKeyChanged={!string.IsNullOrWhiteSpace(model.ApiKey)}",
                    CreatedAt = DateTime.UtcNow
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AI provider settings were saved, but the audit log entry could not be written.");
                TempData["SettingsWarning"] = "Settings were saved, but the audit log could not be updated.";
            }
        }

        TempData["SettingsSuccess"] = "AI assistant settings saved successfully.";
        return Ok(new { success = true, message = "AI assistant settings saved successfully." });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TestAssistantConnection(
        [FromBody] AssistantSettingsViewModel? model,
        CancellationToken cancellationToken)
    {
        if (model == null || !TryValidateModel(model))
        {
            var validationMessage = ModelState.Values
                .SelectMany(value => value.Errors)
                .Select(error => error.ErrorMessage)
                .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));
            return BadRequest(new { error = validationMessage ?? "Check the provider, model and API URL." });
        }

        try
        {
            await _assistant.TestProviderConnectionAsync(
                new AssistantProviderSettingsUpdate(
                    model.Provider,
                    model.BaseUrl,
                    model.Model,
                    model.IsEnabled,
                    model.ApiKey),
                cancellationToken);

            return Ok(new { success = true, message = "AI provider connection successful. Your settings have not been saved yet." });
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "AI provider connection test failed.");
            var statusCode = ex.StatusCode.HasValue ? (int)ex.StatusCode.Value : StatusCodes.Status502BadGateway;
            return StatusCode(statusCode, new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "AI provider connection test could not be started.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }
    }

    private async Task RestoreKeyStatusAsync(
        AssistantSettingsViewModel model,
        CancellationToken cancellationToken)
    {
        model.ApiKey = null;
        ModelState.Remove(nameof(model.ApiKey));
        try
        {
            var current = await _assistant.GetProviderSettingsAsync(cancellationToken);
            model.HasApiKey = current.HasApiKey;
            model.UpdatedAtUtc = current.UpdatedAtUtc;
        }
        catch
        {
            // Preserve validation feedback even if the service is temporarily unavailable.
        }
    }

    private static AssistantSettingsViewModel Map(AssistantProviderSettingsDto settings) => new()
    {
        Provider = settings.Provider,
        BaseUrl = settings.BaseUrl,
        Model = settings.Model,
        IsEnabled = settings.IsEnabled,
        HasApiKey = settings.HasApiKey,
        UpdatedAtUtc = settings.UpdatedAtUtc
    };
}
