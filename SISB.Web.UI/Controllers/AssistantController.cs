using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess;
using SISB.Entities;
using SISB.Web.UI.Services;
using System.Security.Claims;

namespace SISB.Web.UI.Controllers;

[Authorize(Roles = "Owner,Manager")]
public class AssistantController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IInventoryAssistantService _assistant;
    private readonly ILogger<AssistantController> _logger;

    public AssistantController(ApplicationDbContext db, IInventoryAssistantService assistant, ILogger<AssistantController> logger)
    {
        _db = db;
        _assistant = assistant;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var history = await _db.AiChatLogs.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAt)
            .Take(10)
            .Select(x => new AssistantHistoryItem(x.Question, x.CreatedAt))
            .ToListAsync();

        return View(history);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ask([FromBody] AssistantQuestionRequest request, CancellationToken cancellationToken)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Question))
            return BadRequest(new { error = "Please enter a question." });

        var question = request.Question.Trim();
        if (question.Length > 500)
            return BadRequest(new { error = "Question must be 500 characters or fewer." });

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized(new { error = "Please sign in again." });

        try
        {
            var answer = await _assistant.AskAsync(question, cancellationToken);
            var log = new AiChatLog
            {
                UserId = userId,
                Question = question,
                Answer = answer,
                ToolsCalled = "Read-only inventory snapshot",
                CreatedAt = DateTime.UtcNow
            };
            _db.AiChatLogs.Add(log);
            await _db.SaveChangesAsync(cancellationToken);

            return Ok(new { answer, createdAt = log.CreatedAt });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "AI assistant is not configured.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "The AI Assistant is not configured yet. Add Gemini:ApiKey to SISB.Web.Service User Secrets or environment variables." });
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Gemini assistant request failed.");
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "The Gemini AI service could not complete the request. Check the API service logs and Gemini API key." });
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { error = "The AI service took too long to respond. Please try again." });
        }
    }
}

public sealed record AssistantQuestionRequest(string Question);
public sealed record AssistantHistoryItem(string Question, DateTime CreatedAt);
