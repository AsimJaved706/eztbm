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

using Dapper;

namespace EZTBM.Copilot.AiService.Data
{

/// <summary>
/// One row to insert into AiRequestLog. Mirrors db\003_schema_app.sql exactly. Never populate
/// Input/Output/ErrorMessage with the Anthropic API key or the inter-service X-Api-Key.
/// </summary>
public class AiRequestLogEntry
{
    public Guid RequestId { get; }
    public Guid? ConversationId { get; }
    public int StepNo { get; }
    public string StepName { get; }
    public int? CompanyId { get; }
    public int? UserId { get; }
    public string UserRole { get; }
    public string UserQuery { get; }
    public string Input { get; }
    public string Output { get; }
    public string ToolName { get; }
    public string AuthorizationResult { get; }
    public string Model { get; }
    public int? LlmCallNo { get; }
    public string StopReason { get; }
    public int? InputTokens { get; }
    public int? CachedReadTokens { get; }
    public int? CacheWriteTokens { get; }
    public int? OutputTokens { get; }
    public decimal? CostUsd { get; }
    public int? DurationMs { get; }
    public string Status { get; }
    public string ErrorMessage { get; }

    public AiRequestLogEntry(Guid RequestId, Guid? ConversationId, int StepNo, string StepName, int? CompanyId, int? UserId, string UserRole, string UserQuery, string Input, string Output, string ToolName, string AuthorizationResult, string Model, int? LlmCallNo, string StopReason, int? InputTokens, int? CachedReadTokens, int? CacheWriteTokens, int? OutputTokens, decimal? CostUsd, int? DurationMs, string Status, string ErrorMessage)
    {
        this.RequestId = RequestId;
        this.ConversationId = ConversationId;
        this.StepNo = StepNo;
        this.StepName = StepName;
        this.CompanyId = CompanyId;
        this.UserId = UserId;
        this.UserRole = UserRole;
        this.UserQuery = UserQuery;
        this.Input = Input;
        this.Output = Output;
        this.ToolName = ToolName;
        this.AuthorizationResult = AuthorizationResult;
        this.Model = Model;
        this.LlmCallNo = LlmCallNo;
        this.StopReason = StopReason;
        this.InputTokens = InputTokens;
        this.CachedReadTokens = CachedReadTokens;
        this.CacheWriteTokens = CacheWriteTokens;
        this.OutputTokens = OutputTokens;
        this.CostUsd = CostUsd;
        this.DurationMs = DurationMs;
        this.Status = Status;
        this.ErrorMessage = ErrorMessage;
    }
}

public class AiRequestLogRow
{
    public long LogId { get; }
    public Guid RequestId { get; }
    public Guid? ConversationId { get; }
    public int StepNo { get; }
    public string StepName { get; }
    public DateTime Timestamp { get; }
    public int? CompanyId { get; }
    public int? UserId { get; }
    public string UserRole { get; }
    public string UserQuery { get; }
    public string Input { get; }
    public string Output { get; }
    public string ToolName { get; }
    public string AuthorizationResult { get; }
    public string Model { get; }
    public int? LlmCallNo { get; }
    public string StopReason { get; }
    public int? InputTokens { get; }
    public int? CachedReadTokens { get; }
    public int? CacheWriteTokens { get; }
    public int? OutputTokens { get; }
    public decimal? CostUsd { get; }
    public int? DurationMs { get; }
    public string Status { get; }
    public string ErrorMessage { get; }

    public AiRequestLogRow(long LogId, Guid RequestId, Guid? ConversationId, int StepNo, string StepName, DateTime Timestamp, int? CompanyId, int? UserId, string UserRole, string UserQuery, string Input, string Output, string ToolName, string AuthorizationResult, string Model, int? LlmCallNo, string StopReason, int? InputTokens, int? CachedReadTokens, int? CacheWriteTokens, int? OutputTokens, decimal? CostUsd, int? DurationMs, string Status, string ErrorMessage)
    {
        this.LogId = LogId;
        this.RequestId = RequestId;
        this.ConversationId = ConversationId;
        this.StepNo = StepNo;
        this.StepName = StepName;
        this.Timestamp = Timestamp;
        this.CompanyId = CompanyId;
        this.UserId = UserId;
        this.UserRole = UserRole;
        this.UserQuery = UserQuery;
        this.Input = Input;
        this.Output = Output;
        this.ToolName = ToolName;
        this.AuthorizationResult = AuthorizationResult;
        this.Model = Model;
        this.LlmCallNo = LlmCallNo;
        this.StopReason = StopReason;
        this.InputTokens = InputTokens;
        this.CachedReadTokens = CachedReadTokens;
        this.CacheWriteTokens = CacheWriteTokens;
        this.OutputTokens = OutputTokens;
        this.CostUsd = CostUsd;
        this.DurationMs = DurationMs;
        this.Status = Status;
        this.ErrorMessage = ErrorMessage;
    }
}

/// <summary>
/// Per-RequestId aggregate rebuilt from AiRequestLog on demand -- AiCalls/tokens summed from
/// LlmCall rows, CostUsd/DurationMs read from the FinalAnswer row. Lets a reloaded conversation
/// rebuild the same meta line shown live at send time, without storing this redundantly on
/// the Messages table itself (Messages only ever stores RequestId as a pointer back here).
/// </summary>
public class RequestSummary
{
    public Guid RequestId { get; }
    public int AiCalls { get; }
    public int InputTokens { get; }
    public int CachedTokens { get; }
    public int OutputTokens { get; }
    public decimal? CostUsd { get; }
    public int? DurationMs { get; }

    public RequestSummary(Guid RequestId, int AiCalls, int InputTokens, int CachedTokens, int OutputTokens, decimal? CostUsd, int? DurationMs)
    {
        this.RequestId = RequestId;
        this.AiCalls = AiCalls;
        this.InputTokens = InputTokens;
        this.CachedTokens = CachedTokens;
        this.OutputTokens = OutputTokens;
        this.CostUsd = CostUsd;
        this.DurationMs = DurationMs;
    }
}

public class AiRequestLogRepository
{
    public const int PageSize = 100;
    public const int ExportMaxRows = 5000;

    private readonly IDbConnectionFactory _factory;

    public AiRequestLogRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task InsertAsync(AiRequestLogEntry entry, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        await conn.ExecuteAsync(
            @"INSERT INTO AiRequestLog
                (RequestId, ConversationId, StepNo, StepName, CompanyId, UserId, UserRole, UserQuery,
                 Input, Output, ToolName, AuthorizationResult, Model, LlmCallNo, StopReason,
                 InputTokens, CachedReadTokens, CacheWriteTokens, OutputTokens, CostUsd, DurationMs,
                 Status, ErrorMessage)
              VALUES
                (@RequestId, @ConversationId, @StepNo, @StepName, @CompanyId, @UserId, @UserRole, @UserQuery,
                 @Input, @Output, @ToolName, @AuthorizationResult, @Model, @LlmCallNo, @StopReason,
                 @InputTokens, @CachedReadTokens, @CacheWriteTokens, @OutputTokens, @CostUsd, @DurationMs,
                 @Status, @ErrorMessage)",
            entry);
            }
}

    /// <summary>
    /// Full step sequence for one request, ascending by StepNo (readable order). Scoped to
    /// companyId always, and to restrictUserId when the caller isn't an admin -- a non-admin
    /// asking for someone else's requestId gets an empty result, not an error.
    /// </summary>
    public async Task<PagedResult<AiRequestLogRow>> GetByRequestIdAsync(
        Guid requestId, int companyId, int? restrictUserId, int page, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        var skip = (Math.Max(page, 1) - 1) * PageSize;
        var parameters = new { requestId, companyId, restrictUserId, skip, take = PageSize };

        using (var multi = await conn.QueryMultipleAsync(
            @"SELECT * FROM AiRequestLog
              WHERE RequestId = @requestId AND CompanyId = @companyId
                AND (@restrictUserId IS NULL OR UserId = @restrictUserId)
              ORDER BY StepNo ASC
              OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY;

              SELECT COUNT(1) FROM AiRequestLog
              WHERE RequestId = @requestId AND CompanyId = @companyId
                AND (@restrictUserId IS NULL OR UserId = @restrictUserId);",
            parameters))
        {
            var rows = (await multi.ReadAsync<AiRequestLogRow>()).ToList();
            var totalCount = await multi.ReadSingleAsync<int>();
            return new PagedResult<AiRequestLogRow>(rows, totalCount, Math.Max(page, 1), PageSize);
        }
            }
}

    /// <summary>
    /// Newest-first by LogId, optionally filtered to one conversation. Scoped to companyId
    /// always, and to restrictUserId when the caller isn't an admin (see GetByRequestIdAsync).
    /// </summary>
    public async Task<PagedResult<AiRequestLogRow>> GetByConversationOrAllAsync(
        Guid? conversationId, int companyId, int? restrictUserId, int page,
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        var skip = (Math.Max(page, 1) - 1) * PageSize;
        var parameters = new { conversationId, companyId, restrictUserId, fromDate, toDate, skip, take = PageSize };

        using (var multi = await conn.QueryMultipleAsync(
            @"SELECT * FROM AiRequestLog
              WHERE (@conversationId IS NULL OR ConversationId = @conversationId)
                AND CompanyId = @companyId
                AND (@restrictUserId IS NULL OR UserId = @restrictUserId)
                AND (@fromDate IS NULL OR Timestamp >= @fromDate)
                AND (@toDate IS NULL OR Timestamp < @toDate)
              ORDER BY LogId DESC
              OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY;

              SELECT COUNT(1) FROM AiRequestLog
              WHERE (@conversationId IS NULL OR ConversationId = @conversationId)
                AND CompanyId = @companyId
                AND (@restrictUserId IS NULL OR UserId = @restrictUserId)
                AND (@fromDate IS NULL OR Timestamp >= @fromDate)
                AND (@toDate IS NULL OR Timestamp < @toDate);",
            parameters))
        {
            var rows = (await multi.ReadAsync<AiRequestLogRow>()).ToList();
            var totalCount = await multi.ReadSingleAsync<int>();
            return new PagedResult<AiRequestLogRow>(rows, totalCount, Math.Max(page, 1), PageSize);
        }
            }
}

    /// <summary>
    /// Builds a <see cref="RequestSummary"/> per distinct RequestId passed in. Scoped to
    /// companyId -- the caller (ConversationsController) has already verified the conversation
    /// belongs to the requesting user before this is ever called, so this is defense-in-depth,
    /// not the primary access check.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, RequestSummary>> GetRequestSummariesAsync(
        IEnumerable<Guid> requestIds, int companyId, CancellationToken ct = default)
    {
        var ids = requestIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, RequestSummary>();

        using (var conn = _factory.Create())
        {
        var rows = await conn.QueryAsync<RequestSummary>(
            @"SELECT RequestId,
                     SUM(CASE WHEN StepName = 'LlmCall' THEN 1 ELSE 0 END) AS AiCalls,
                     SUM(CASE WHEN StepName = 'LlmCall' THEN ISNULL(InputTokens, 0) ELSE 0 END) AS InputTokens,
                     SUM(CASE WHEN StepName = 'LlmCall' THEN ISNULL(CachedReadTokens, 0) ELSE 0 END) AS CachedTokens,
                     SUM(CASE WHEN StepName = 'LlmCall' THEN ISNULL(OutputTokens, 0) ELSE 0 END) AS OutputTokens,
                     MAX(CASE WHEN StepName = 'FinalAnswer' THEN CostUsd END) AS CostUsd,
                     MAX(CASE WHEN StepName = 'FinalAnswer' THEN DurationMs END) AS DurationMs
              FROM AiRequestLog
              WHERE RequestId IN @ids AND CompanyId = @companyId
              GROUP BY RequestId",
            new { ids, companyId });
        return rows.ToDictionary(r => r.RequestId);
            }
}

    /// <summary>
    /// Same scoping/filters as the two listing methods above, but unpaged (capped at
    /// <see cref="ExportMaxRows"/>) for the Export to CSV action.
    /// </summary>
    public async Task<IReadOnlyList<AiRequestLogRow>> GetScopedForExportAsync(
        Guid? requestId, Guid? conversationId, int companyId, int? restrictUserId,
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {

        if (requestId.HasValue)
        {
            var rid = requestId.Value;
            var rows = await conn.QueryAsync<AiRequestLogRow>(
                @"SELECT TOP (@maxRows) * FROM AiRequestLog
                  WHERE RequestId = @rid AND CompanyId = @companyId
                    AND (@restrictUserId IS NULL OR UserId = @restrictUserId)
                  ORDER BY StepNo ASC",
                new { rid, companyId, restrictUserId, maxRows = ExportMaxRows });
            return rows.ToList();
        }

        var allRows = await conn.QueryAsync<AiRequestLogRow>(
            @"SELECT TOP (@maxRows) * FROM AiRequestLog
              WHERE (@conversationId IS NULL OR ConversationId = @conversationId)
                AND CompanyId = @companyId
                AND (@restrictUserId IS NULL OR UserId = @restrictUserId)
                AND (@fromDate IS NULL OR Timestamp >= @fromDate)
                AND (@toDate IS NULL OR Timestamp < @toDate)
              ORDER BY LogId DESC",
            new { conversationId, companyId, restrictUserId, fromDate, toDate, maxRows = ExportMaxRows });
        return allRows.ToList();
            }
}
}
}
