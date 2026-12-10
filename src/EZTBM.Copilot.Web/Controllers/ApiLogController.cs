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
using EZTBM.Copilot.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.Web.Controllers
{

/// <summary>ApiLog page (client-requested): every ApiCallLog row -- the real endpoint/hop level payloads sent between Web, AiService and Anthropic -- newest first (or OperationSequenceNo order when filtered to one requestId, per AiService). Previously ApiCallLog was only visible by querying the database directly.</summary>
[TypeFilter(typeof(SessionAuthFilter))]
public class ApiLogController : Controller
{
    private readonly AiServiceClient _ai;

    public ApiLogController(AiServiceClient ai)
    {
        _ai = ai;
    }

    public async Task<IActionResult> Index(
        Guid? requestId, Guid? conversationId, int page = 1, DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        var info = HttpContext.Session.GetUserInfo();
        var result = await _ai.GetApiCallLogsAsync(info.UserId, requestId, conversationId, page, fromDate, InclusiveEndOfDay(toDate), ct);

        ViewBag.RequestId = requestId;
        ViewBag.ConversationId = conversationId;
        ViewBag.Page = page;
        ViewBag.TotalCount = result.TotalCount;
        ViewBag.PageSize = result.PageSize;
        ViewBag.FromDate = fromDate;
        ViewBag.ToDate = toDate;
        ViewBag.UserInfo = info;

        return View(result.Rows);
    }

    public async Task<IActionResult> Export(Guid? requestId, Guid? conversationId, DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        var info = HttpContext.Session.GetUserInfo();
        var rows = await _ai.GetApiCallLogsExportAsync(info.UserId, requestId, conversationId, fromDate, InclusiveEndOfDay(toDate), ct);

        var headers = new[]
        {
            "ApiCallLogId", "RequestId", "ConversationId", "OperationSequenceNo", "CreatedAtUtc", "QueryStage",
            "EndpointName", "EndpointDetail", "EndpointUrl", "EndpointProtocol", "AuthType",
            "AdditionalInstructionsSource", "RequestPayload", "ResponsePayload", "DurationMs", "Status", "ErrorMessage"
        };
        var csvRows = rows.Select(r => (IReadOnlyList<object>)new object[]
        {
            r.ApiCallLogId, r.RequestId, r.ConversationId, r.OperationSequenceNo, r.CreatedAtUtc, r.QueryStage,
            r.EndpointName, r.EndpointDetail, r.EndpointUrl, r.EndpointProtocol, r.AuthType,
            r.AdditionalInstructionsSource, r.RequestPayload, r.ResponsePayload, r.DurationMs, r.Status, r.ErrorMessage
        });

        var csvBytes = CsvWriter.Write(headers, csvRows);
        return File(csvBytes, "text/csv", "ApiCallLog.csv");
    }

    private static DateTime? InclusiveEndOfDay(DateTime? toDate) => toDate?.Date.AddDays(1);
}
}
