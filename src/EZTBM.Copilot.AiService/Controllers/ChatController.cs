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

using EZTBM.Copilot.AiService.Config;
using EZTBM.Copilot.AiService.Orchestration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace EZTBM.Copilot.AiService.Controllers
{

[Route("api/chat")]
public class ChatController : ControllerBase
{
    private readonly ChatOrchestrator _orchestrator;
    private readonly OrchestrationOptions _options;

    public ChatController(ChatOrchestrator orchestrator, IOptions<OrchestrationOptions> options)
    {
        _orchestrator = orchestrator;
        _options = options.Value;
    }

    /// <summary>POST /api/chat — brief 4.4. Body: { userId, conversationId?, message }.</summary>
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] ChatRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest("message is required.");

        if (request.Message.Length > _options.MaxMessageLength)
            return BadRequest($"message exceeds the maximum length of {_options.MaxMessageLength} characters.");

        try
        {
            var response = await _orchestrator.HandleChatAsync(request, ct);
            return Ok(response);
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }
}
}
