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

/// <summary>Log page (brief 4.3) — every AiRequestLog field, newest first (or StepNo order when filtered to one requestId, per AiService).</summary>
[TypeFilter(typeof(SessionAuthFilter))]
public class LogController : Controller
{
    private readonly AiServiceClient _ai;

    public LogController(AiServiceClient ai)
    {
        _ai = ai;
    }

    public async Task<IActionResult> Index(
        Guid? requestId, Guid? conversationId, int page = 1, DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        var info = HttpContext.Session.GetUserInfo();
        var result = await _ai.GetLogsAsync(info.UserId, requestId, conversationId, page, fromDate, InclusiveEndOfDay(toDate), ct);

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
        var rows = await _ai.GetLogsExportAsync(info.UserId, requestId, conversationId, fromDate, InclusiveEndOfDay(toDate), ct);

        var headers = new[]
        {
            "LogId", "RequestId", "ConversationId", "StepNo", "StepName", "Timestamp", "CompanyId", "UserId",
            "UserRole", "UserQuery", "Input", "Output", "ToolName", "AuthorizationResult", "Model", "LlmCallNo",
            "StopReason", "InputTokens", "CachedReadTokens", "CacheWriteTokens", "OutputTokens", "CostUsd",
            "DurationMs", "Status", "ErrorMessage"
        };
        var csvRows = rows.Select(r => (IReadOnlyList<object>)new object[]
        {
            r.LogId, r.RequestId, r.ConversationId, r.StepNo, r.StepName, r.Timestamp, r.CompanyId, r.UserId,
            r.UserRole, r.UserQuery, r.Input, r.Output, r.ToolName, r.AuthorizationResult, r.Model, r.LlmCallNo,
            r.StopReason, r.InputTokens, r.CachedReadTokens, r.CacheWriteTokens, r.OutputTokens, r.CostUsd,
            r.DurationMs, r.Status, r.ErrorMessage
        });

        var csvBytes = CsvWriter.Write(headers, csvRows);
        return File(csvBytes, "text/csv", "AiRequestLog.csv");
    }

    /// <summary>The "To" date picker is date-only; bump to the start of the next day so the whole selected day is included.</summary>
    private static DateTime? InclusiveEndOfDay(DateTime? toDate) => toDate?.Date.AddDays(1);
}
}
