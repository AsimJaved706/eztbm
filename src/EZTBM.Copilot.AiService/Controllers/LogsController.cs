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

using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Data;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.AiService.Controllers
{

[Route("api/logs")]
public class LogsController : ControllerBase
{
    private readonly AiRequestLogRepository _logs;
    private readonly UserScopeLoader _scopeLoader;

    public LogsController(AiRequestLogRepository logs, UserScopeLoader scopeLoader)
    {
        _logs = logs;
        _scopeLoader = scopeLoader;
    }

    /// <summary>
    /// GET /api/logs?requestId=&amp;conversationId=&amp;requestingUserId=&amp;page= (brief 4.4,
    /// scoped per the admin-role plan). Page size 100. When filtered to one requestId: ascending
    /// by StepNo (readable sequence). Otherwise: newest-first by LogId.
    ///
    /// Scoping: the requester's scope is re-derived from the database every call. CIO/TBM Admin
    /// see all requests in their own company; everyone else sees only their own rows. Nobody ever
    /// sees another company's data -- a non-admin passing another user's requestId/conversationId
    /// simply gets an empty result, matching the "don't reveal, just return nothing" pattern the
    /// tools already use for cross-company/out-of-scope access.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] int requestingUserId, [FromQuery] Guid? requestId, [FromQuery] Guid? conversationId,
        [FromQuery] int page = 1, [FromQuery] DateTime? fromDate = null, [FromQuery] DateTime? toDate = null,
        CancellationToken ct = default)
    {
        try
        {
            var scope = await _scopeLoader.LoadAsync(requestingUserId);
            int? restrictUserId = scope.IsAdmin ? (int?)null : scope.UserId;

            var result = requestId.HasValue
                ? await _logs.GetByRequestIdAsync(requestId.Value, scope.CompanyId, restrictUserId, page, ct)
                : await _logs.GetByConversationOrAllAsync(conversationId, scope.CompanyId, restrictUserId, page, fromDate, toDate, ct);

            return Ok(result);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }

    /// <summary>
    /// GET /api/logs/export?requestId=&amp;conversationId=&amp;requestingUserId= -- same scoping
    /// as Get(), but unpaged (capped at AiRequestLogRepository.ExportMaxRows) for the Web app's
    /// Export to CSV action.
    /// </summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] int requestingUserId, [FromQuery] Guid? requestId, [FromQuery] Guid? conversationId,
        [FromQuery] DateTime? fromDate = null, [FromQuery] DateTime? toDate = null, CancellationToken ct = default)
    {
        try
        {
            var scope = await _scopeLoader.LoadAsync(requestingUserId);
            int? restrictUserId = scope.IsAdmin ? (int?)null : scope.UserId;

            var rows = await _logs.GetScopedForExportAsync(requestId, conversationId, scope.CompanyId, restrictUserId, fromDate, toDate, ct);
            return Ok(rows);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }
}
}
