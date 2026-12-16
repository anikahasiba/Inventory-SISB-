using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace SISB.Web.Service.Services;

public sealed record AssistantRuntimeSettings(
    string Provider,
    string BaseUrl,
    string Model,
    bool IsEnabled,
    string? ApiKey,
    DateTime? UpdatedAtUtc)
{
    public bool HasApiKey => !string.IsNullOrWhiteSpace(ApiKey);
}

public sealed record AssistantSettingsUpdate(
    string Provider,
    string BaseUrl,
    string Model,
    bool IsEnabled,
    string? ApiKey);

public interface IAssistantSettingsStore
{
    Task<AssistantRuntimeSettings> GetAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AssistantSettingsUpdate settings, CancellationToken cancellationToken = default);
}

public sealed class JsonAssistantSettingsStore : IAssistantSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly SemaphoreSlim FileLock = new(1, 1);

    private readonly string _filePath;
    private readonly IDataProtector _protector;

    public JsonAssistantSettingsStore(string filePath, IDataProtectionProvider protectionProvider)
    {
        _filePath = filePath;
        _protector = protectionProvider.CreateProtector("SISB.Assistant.ProviderSettings.v1");
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
    }

    public async Task<AssistantRuntimeSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        await FileLock.WaitAsync(cancellationToken);
        try
        {
            var saved = await ReadSavedAsync(cancellationToken);
            if (saved == null)
            {
                return new AssistantRuntimeSettings(
                    "Gemini",
                    "https://generativelanguage.googleapis.com",
                    "gemini-3.5-flash-lite",
                    true,
                    null,
                    null);
            }

            string? apiKey = null;
            if (!string.IsNullOrWhiteSpace(saved.ProtectedApiKey))
            {
                try
                {
                    apiKey = _protector.Unprotect(saved.ProtectedApiKey);
                }
                catch (CryptographicException ex)
                {
                    throw new InvalidOperationException(
                        "The saved AI provider key cannot be decrypted. Check the SISB Web Service data-protection key directory.",
                        ex);
                }
            }

            return new AssistantRuntimeSettings(
                saved.Provider,
                saved.BaseUrl,
                saved.Model,
                saved.IsEnabled,
                apiKey,
                saved.UpdatedAtUtc);
        }
        finally
        {
            FileLock.Release();
        }
    }

    public async Task SaveAsync(
        AssistantSettingsUpdate settings,
        CancellationToken cancellationToken = default)
    {
        await FileLock.WaitAsync(cancellationToken);
        try
        {
            var current = await ReadSavedAsync(cancellationToken);
            var protectedApiKey = current?.ProtectedApiKey;

            if (!string.IsNullOrWhiteSpace(settings.ApiKey))
                protectedApiKey = _protector.Protect(settings.ApiKey.Trim());

            var saved = new PersistedAssistantSettings
            {
                Provider = settings.Provider,
                BaseUrl = settings.BaseUrl.Trim().TrimEnd('/'),
                Model = settings.Model.Trim(),
                IsEnabled = settings.IsEnabled,
                ProtectedApiKey = protectedApiKey,
                UpdatedAtUtc = DateTime.UtcNow
            };

            var json = JsonSerializer.Serialize(saved, JsonOptions);
            var temporaryPath = _filePath + ".tmp";
            await File.WriteAllTextAsync(temporaryPath, json, cancellationToken);
            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        finally
        {
            FileLock.Release();
        }
    }

    private async Task<PersistedAssistantSettings?> ReadSavedAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
            return null;

        try
        {
            var json = await File.ReadAllTextAsync(_filePath, cancellationToken);
            return JsonSerializer.Deserialize<PersistedAssistantSettings>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                "The saved AI provider settings file is invalid. Restore the last valid copy or remove the file to use defaults.",
                ex);
        }
    }

    private sealed class PersistedAssistantSettings
    {
        public string Provider { get; set; } = "Gemini";
        public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com";
        public string Model { get; set; } = "gemini-3.5-flash-lite";
        public bool IsEnabled { get; set; } = true;
        public string? ProtectedApiKey { get; set; }
        public DateTime? UpdatedAtUtc { get; set; }
    }
}
