using System.ComponentModel.DataAnnotations;

namespace SISB.Web.UI.ViewModels.Assistant;

public sealed class AssistantSettingsViewModel
{
    [Required]
    [RegularExpression("^(Gemini|OpenAICompatible)$", ErrorMessage = "Choose a supported AI provider.")]
    public string Provider { get; set; } = "Gemini";

    [Required, StringLength(500)]
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com";

    [Required, StringLength(150)]
    public string Model { get; set; } = "gemini-3.5-flash-lite";

    [StringLength(2048)]
    public string? ApiKey { get; set; }

    public bool IsEnabled { get; set; } = true;

    public bool HasApiKey { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }
}
