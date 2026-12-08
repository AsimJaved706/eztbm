using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using EZTBM.Copilot.AiService.Data;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.AiService.Controllers
{

/// <summary>
/// A Messages row plus (for assistant messages only, when available) the same aiCalls/
/// tokens/cost/duration stats the chat page shows live at send time -- rebuilt from
/// AiRequestLog by RequestId rather than ever duplicated onto the Messages table itself.
/// All six stats fields are null together for a user message, or for an assistant message
/// whose RequestId has no matching log rows (shouldn't happen in practice, but no crash either way).
/// </summary>
public class MessageWithStatsDto
{
    public Guid MessageId { get; }
    public Guid ConversationId { get; }
    public Guid? RequestId { get; }
    public string Role { get; }
    public string Content { get; }
    public DateTime CreatedAt { get; }
    public int? AiCalls { get; }
    public int? InputTokens { get; }
    public int? CachedTokens { get; }
    public int? OutputTokens { get; }
    public decimal? CostUsd { get; }
    public int? DurationMs { get; }

    public MessageWithStatsDto(MessageRow row, RequestSummary summary)
    {
        MessageId = row.MessageId;
        ConversationId = row.ConversationId;
        RequestId = row.RequestId;
        Role = row.Role;
        Content = row.Content;
        CreatedAt = row.CreatedAt;
        AiCalls = summary?.AiCalls;
        InputTokens = summary?.InputTokens;
        CachedTokens = summary?.CachedTokens;
        OutputTokens = summary?.OutputTokens;
        CostUsd = summary?.CostUsd;
        DurationMs = summary?.DurationMs;
    }
}

[Route("api/conversations")]
public class ConversationsController : ControllerBase
{
    private readonly ConversationRepository _conversations;
    private readonly MessageRepository _messages;
    private readonly AiRequestLogRepository _logs;

    public ConversationsController(ConversationRepository conversations, MessageRepository messages, AiRequestLogRepository logs)
    {
        _conversations = conversations;
        _messages = messages;
        _logs = logs;
    }

    /// <summary>GET /api/conversations?userId= — list the user's conversations, newest first.</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int userId, CancellationToken ct)
    {
        var rows = await _conversations.ListByUserAsync(userId, ct);
        return Ok(rows);
    }

    /// <summary>GET /api/conversations/{id}/messages?userId= — verify ownership, else 403.</summary>
    [HttpGet("{id:guid}/messages")]
    public async Task<IActionResult> GetMessages(Guid id, [FromQuery] int userId, CancellationToken ct)
    {
        var conversation = await _conversations.GetAsync(id, ct);
        if (conversation is null) return NotFound();
        if (conversation.UserId != userId) return StatusCode(StatusCodes.Status403Forbidden);

        var rows = await _messages.GetAllAsync(id, ct);

        var requestIds = rows.Where(r => r.RequestId.HasValue).Select(r => r.RequestId.Value);
        var summaries = await _logs.GetRequestSummariesAsync(requestIds, conversation.CompanyId, ct);

        var result = rows.Select(r => new MessageWithStatsDto(
            r, r.RequestId.HasValue && summaries.TryGetValue(r.RequestId.Value, out var s) ? s : null));

        return Ok(result);
    }
}
}
