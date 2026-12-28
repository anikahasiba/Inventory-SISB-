using System.Security.Claims;
using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities;
using SISB.Facade.Interface;
using SISB.Web.UI.Services;
using SISB.Web.UI.ViewModels.Assistant;

namespace SISB.Web.UI.Controllers.Admin;

[Authorize(Roles = "Owner,Manager")]
public sealed class AssistantController : Controller
{
    private readonly IInventoryAssistantService _assistant;
    private readonly IAiChatLogFacade _chatLogFacade;
    private readonly ILogger<AssistantController> _logger;

    public AssistantController(
        IInventoryAssistantService assistant,
        IAiChatLogFacade chatLogFacade,
        ILogger<AssistantController> logger)
    {
        _assistant = assistant;
        _chatLogFacade = chatLogFacade;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return Challenge();

        var history = await _chatLogFacade.GetRecentForUserAsync(userId, 10);
        var model = history
            .Select(item => new AssistantHistoryItem
            {
                Question = item.Question,
                CreatedAt = item.CreatedAt
            })
            .ToList();

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ask(
        [FromBody] AssistantQuestionRequest? request,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized(new { error = "Your sign-in session is no longer valid. Please sign in again." });

        if (request == null || string.IsNullOrWhiteSpace(request.Question))
            return BadRequest(new { error = "Please enter a question." });

        var question = request.Question.Trim();
        if (question.Length > 500)
            return BadRequest(new { error = "Your question must be 500 characters or fewer." });

        var history = request.History ?? new List<AssistantConversationTurn>();
        if (history.Count > 8 ||
            history.Any(turn =>
                turn == null ||
                (turn.Role != "user" && turn.Role != "assistant") ||
                string.IsNullOrWhiteSpace(turn.Content) ||
                turn.Content.Length > 8000) ||
            history.Sum(turn => turn?.Content?.Length ?? 0) > 24000)
        {
            return BadRequest(new
            {
                error = "Conversation context is invalid or too long. Start a new chat and try again."
            });
        }

        try
        {
            var answer = await _assistant.AskAsync(question, history, cancellationToken);

            // Chat history is scoped to the signed-in user. A history write failure
            // must not discard an answer that Gemini has already returned.
            try
            {
                await _chatLogFacade.AddAiChatLogAsync(new AiChatLog
                {
                    UserId = userId,
                    Question = question,
                    Answer = answer,
                    ToolsCalled = "ConfiguredProviderInventorySnapshot",
                    Tokens = 0,
                    CreatedAt = DateTime.UtcNow
                });
            }
            catch (Exception logException)
            {
                _logger.LogWarning(logException, "Could not save AI assistant history for the current user.");
            }

            return Ok(new { answer });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "AI assistant configuration is incomplete.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "The AI assistant is disabled or not configured. Ask the Owner to check Settings." });
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "The configured SISB AI provider request failed with HTTP status {StatusCode}.",
                ex.StatusCode.HasValue ? (int)ex.StatusCode.Value : 0);

            var statusCode = ex.StatusCode switch
            {
                HttpStatusCode.TooManyRequests => StatusCodes.Status429TooManyRequests,
                HttpStatusCode.ServiceUnavailable => StatusCodes.Status503ServiceUnavailable,
                HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => StatusCodes.Status504GatewayTimeout,
                _ => StatusCodes.Status502BadGateway
            };

            return StatusCode(statusCode, new
            {
                error = ex.Message
            });
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "The configured SISB AI provider request timed out.");
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { error = "The AI request timed out. Please try again." });
        }
    }
}

public sealed record AssistantQuestionRequest(string Question, List<AssistantConversationTurn>? History = null);
