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

using EZTBM.Copilot.Web.Filters;
using EZTBM.Copilot.Web.Models;
using EZTBM.Copilot.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.Web.Controllers
{

/// <summary>Chat page (brief 4.2). SessionAuthFilter bounces unauthenticated visitors to /Login.</summary>
[TypeFilter(typeof(SessionAuthFilter))]
public class ChatController : Controller
{
    // Must match AiService's OrchestrationOptions.MaxMessageLength -- checked here too so an
    // over-length message gets a clean 400 with a real message from THIS app, instead of
    // AiService's own 400 reaching AiServiceClient.ChatAsync's EnsureSuccessStatusCode() and
    // surfacing as an unhandled exception / generic error page.
    private const int MaxMessageLength = 4000;

    private readonly AiServiceClient _ai;

    public ChatController(AiServiceClient ai)
    {
        _ai = ai;
    }

    /// <summary>
    /// conversationId is optional and only ever comes from our own "?conversationId=" URL
    /// (pushed into the address bar client-side when a conversation is opened/created) -- its
    /// only purpose is surviving a browser refresh, matching how ChatGPT et al. keep the open
    /// conversation in the URL. GetMessages re-validates ownership regardless of this value.
    /// </summary>
    public async Task<IActionResult> Index(Guid? conversationId, CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        var conversations = await _ai.GetConversationsAsync(info.UserId, ct);
        ViewBag.UserInfo = info;
        ViewBag.OpenConversationId = conversationId;
        return View(conversations);
    }

    /// <summary>AJAX GET — messages for a clicked conversation in the sidebar.</summary>
    [HttpGet]
    public async Task<IActionResult> GetMessages(Guid conversationId, CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        var messages = await _ai.GetMessagesAsync(conversationId, info.UserId, ct);
        return Json(messages);
    }

    /// <summary>AJAX POST — calls AiService and returns the full ChatResponse JSON to the browser as-is.</summary>
    [HttpPost]
    public async Task<IActionResult> Send([FromBody] SendMessageDto dto, CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        if (string.IsNullOrWhiteSpace(dto.Message))
            return BadRequest("message is required.");

        if (dto.Message.Length > MaxMessageLength)
            return BadRequest($"message exceeds the maximum length of {MaxMessageLength} characters.");

        var response = await _ai.ChatAsync(info.UserId, dto.ConversationId, dto.Message, ct);
        return Json(response);
    }
}
}
