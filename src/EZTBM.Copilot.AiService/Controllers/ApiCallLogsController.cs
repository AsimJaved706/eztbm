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

/// <summary>
/// GET /api/apicalllogs -- the ApiCallLog equivalent of LogsController (brief: the client asked
/// for a page to view ApiCallLog, which previously was only visible by querying the database
/// directly). ApiCallLog has no CompanyId/UserId columns of its own, so scoping is done in
/// ApiCallLogRepository by joining through AiRequestLog on RequestId. Same "don't reveal, just
/// return nothing" pattern as LogsController: a non-admin passing another user's
/// requestId/conversationId simply gets an empty result.
/// </summary>
[Route("api/apicalllogs")]
public class ApiCallLogsController : ControllerBase
{
    private readonly ApiCallLogRepository _apiCallLogs;
    private readonly UserScopeLoader _scopeLoader;

    public ApiCallLogsController(ApiCallLogRepository apiCallLogs, UserScopeLoader scopeLoader)
    {
        _apiCallLogs = apiCallLogs;
        _scopeLoader = scopeLoader;
    }

    /// <summary>
    /// GET /api/apicalllogs?requestId=&amp;conversationId=&amp;requestingUserId=&amp;page=. Page
    /// size 100. When filtered to one requestId: ascending by OperationSequenceNo. Otherwise:
    /// newest-first by ApiCallLogId.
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

            var result = await _apiCallLogs.GetScopedAsync(requestId, conversationId, scope.CompanyId, restrictUserId, page, fromDate, toDate, ct);
            return Ok(result);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }

    /// <summary>
    /// GET /api/apicalllogs/export?requestId=&amp;conversationId=&amp;requestingUserId= -- same
    /// scoping as Get(), but unpaged (capped at ApiCallLogRepository.ExportMaxRows) for the Web
    /// app's Export to CSV action.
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

            var rows = await _apiCallLogs.GetScopedForExportAsync(requestId, conversationId, scope.CompanyId, restrictUserId, fromDate, toDate, ct);
            return Ok(rows);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }
}
}
