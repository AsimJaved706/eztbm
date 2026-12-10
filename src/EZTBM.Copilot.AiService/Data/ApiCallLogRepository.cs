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
/// One row to insert into ApiCallLog. Mirrors db\006_api_call_log.sql exactly. Tracks each
/// actual network hop (Web -> AiService, AiService -> Anthropic) separately from AiRequestLog,
/// which tracks orchestrator *steps*. AuthType must describe the mechanism only
/// (e.g. "Bearer {ANTHROPIC_API_KEY}") -- never the real secret value.
/// </summary>
public class ApiCallLogEntry
{
    public Guid RequestId { get; }
    public Guid? ConversationId { get; }
    public int OperationSequenceNo { get; }
    public string QueryStage { get; }
    public string EndpointName { get; }
    public string EndpointDetail { get; }
    public string EndpointUrl { get; }
    public string EndpointProtocol { get; }
    public string AuthType { get; }
    public string AdditionalInstructionsSource { get; }
    public string RequestPayload { get; }
    public string ResponsePayload { get; }
    public int? DurationMs { get; }
    public string Status { get; }
    public string ErrorMessage { get; }

    public ApiCallLogEntry(Guid RequestId, Guid? ConversationId, int OperationSequenceNo, string QueryStage, string EndpointName, string EndpointDetail, string EndpointUrl, string EndpointProtocol, string AuthType, string AdditionalInstructionsSource, string RequestPayload, string ResponsePayload, int? DurationMs, string Status, string ErrorMessage)
    {
        this.RequestId = RequestId;
        this.ConversationId = ConversationId;
        this.OperationSequenceNo = OperationSequenceNo;
        this.QueryStage = QueryStage;
        this.EndpointName = EndpointName;
        this.EndpointDetail = EndpointDetail;
        this.EndpointUrl = EndpointUrl;
        this.EndpointProtocol = EndpointProtocol;
        this.AuthType = AuthType;
        this.AdditionalInstructionsSource = AdditionalInstructionsSource;
        this.RequestPayload = RequestPayload;
        this.ResponsePayload = ResponsePayload;
        this.DurationMs = DurationMs;
        this.Status = Status;
        this.ErrorMessage = ErrorMessage;
    }
}

public class ApiCallLogRow
{
    public long ApiCallLogId { get; }
    public Guid? ConversationId { get; }
    public Guid RequestId { get; }
    public int OperationSequenceNo { get; }
    public DateTime CreatedAtUtc { get; }
    public string QueryStage { get; }
    public string EndpointName { get; }
    public string EndpointDetail { get; }
    public string EndpointUrl { get; }
    public string EndpointProtocol { get; }
    public string AuthType { get; }
    public string AdditionalInstructionsSource { get; }
    public string RequestPayload { get; }
    public string ResponsePayload { get; }
    public int? DurationMs { get; }
    public string Status { get; }
    public string ErrorMessage { get; }

    public ApiCallLogRow(long ApiCallLogId, Guid? ConversationId, Guid RequestId, int OperationSequenceNo, DateTime CreatedAtUtc, string QueryStage, string EndpointName, string EndpointDetail, string EndpointUrl, string EndpointProtocol, string AuthType, string AdditionalInstructionsSource, string RequestPayload, string ResponsePayload, int? DurationMs, string Status, string ErrorMessage)
    {
        this.ApiCallLogId = ApiCallLogId;
        this.ConversationId = ConversationId;
        this.RequestId = RequestId;
        this.OperationSequenceNo = OperationSequenceNo;
        this.CreatedAtUtc = CreatedAtUtc;
        this.QueryStage = QueryStage;
        this.EndpointName = EndpointName;
        this.EndpointDetail = EndpointDetail;
        this.EndpointUrl = EndpointUrl;
        this.EndpointProtocol = EndpointProtocol;
        this.AuthType = AuthType;
        this.AdditionalInstructionsSource = AdditionalInstructionsSource;
        this.RequestPayload = RequestPayload;
        this.ResponsePayload = ResponsePayload;
        this.DurationMs = DurationMs;
        this.Status = Status;
        this.ErrorMessage = ErrorMessage;
    }
}

public class ApiCallLogRepository
{
    public const int PageSize = 100;
    public const int ExportMaxRows = 5000;

    private readonly IDbConnectionFactory _factory;

    public ApiCallLogRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task InsertAsync(ApiCallLogEntry entry, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        await conn.ExecuteAsync(
            @"INSERT INTO ApiCallLog
                (RequestId, ConversationId, OperationSequenceNo, QueryStage, EndpointName, EndpointDetail,
                 EndpointUrl, EndpointProtocol, AuthType, AdditionalInstructionsSource,
                 RequestPayload, ResponsePayload, DurationMs, Status, ErrorMessage)
              VALUES
                (@RequestId, @ConversationId, @OperationSequenceNo, @QueryStage, @EndpointName, @EndpointDetail,
                 @EndpointUrl, @EndpointProtocol, @AuthType, @AdditionalInstructionsSource,
                 @RequestPayload, @ResponsePayload, @DurationMs, @Status, @ErrorMessage)",
            entry);
            }
}

    /// <summary>Full hop sequence for one request, ascending by OperationSequenceNo.</summary>
    public async Task<IReadOnlyList<ApiCallLogRow>> GetByRequestIdAsync(Guid requestId, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        var rows = await conn.QueryAsync<ApiCallLogRow>(
            "SELECT * FROM ApiCallLog WHERE RequestId = @requestId ORDER BY OperationSequenceNo ASC",
            new { requestId });
        return rows.ToList();
            }
}

    /// <summary>
    /// Scoped, paged listing for the Web ApiLog page -- mirrors AiRequestLogRepository's two
    /// listing methods, but ApiCallLog has no CompanyId/UserId columns of its own, so scoping is
    /// done by joining through AiRequestLog on RequestId (every chat request already has a
    /// company/user-tagged AiRequestLog row with the same RequestId). When filtered to a single
    /// requestId: ascending by OperationSequenceNo (readable sequence). Otherwise: newest-first
    /// by ApiCallLogId. Scoped to companyId always, and to restrictUserId when the caller isn't
    /// an admin -- a non-admin asking for someone else's requestId/conversationId gets an empty
    /// result, not an error.
    /// </summary>
    public async Task<PagedResult<ApiCallLogRow>> GetScopedAsync(
        Guid? requestId, Guid? conversationId, int companyId, int? restrictUserId, int page,
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        var skip = (Math.Max(page, 1) - 1) * PageSize;

        if (requestId.HasValue)
        {
            var rid = requestId.Value;
            var parameters = new { rid, companyId, restrictUserId, skip, take = PageSize };
            using (var multi = await conn.QueryMultipleAsync(
                @"SELECT acl.* FROM ApiCallLog acl
                  WHERE acl.RequestId = @rid
                    AND acl.RequestId IN (
                        SELECT DISTINCT RequestId FROM AiRequestLog
                        WHERE CompanyId = @companyId AND (@restrictUserId IS NULL OR UserId = @restrictUserId))
                  ORDER BY acl.OperationSequenceNo ASC
                  OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY;

                  SELECT COUNT(1) FROM ApiCallLog acl
                  WHERE acl.RequestId = @rid
                    AND acl.RequestId IN (
                        SELECT DISTINCT RequestId FROM AiRequestLog
                        WHERE CompanyId = @companyId AND (@restrictUserId IS NULL OR UserId = @restrictUserId));",
                parameters))
            {
                var rows = (await multi.ReadAsync<ApiCallLogRow>()).ToList();
                var totalCount = await multi.ReadSingleAsync<int>();
                return new PagedResult<ApiCallLogRow>(rows, totalCount, Math.Max(page, 1), PageSize);
            }
        }

        var allParameters = new { conversationId, companyId, restrictUserId, fromDate, toDate, skip, take = PageSize };
        using (var multi = await conn.QueryMultipleAsync(
            @"SELECT acl.* FROM ApiCallLog acl
              WHERE (@conversationId IS NULL OR acl.ConversationId = @conversationId)
                AND acl.RequestId IN (
                    SELECT DISTINCT RequestId FROM AiRequestLog
                    WHERE CompanyId = @companyId AND (@restrictUserId IS NULL OR UserId = @restrictUserId))
                AND (@fromDate IS NULL OR acl.CreatedAtUtc >= @fromDate)
                AND (@toDate IS NULL OR acl.CreatedAtUtc < @toDate)
              ORDER BY acl.ApiCallLogId DESC
              OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY;

              SELECT COUNT(1) FROM ApiCallLog acl
              WHERE (@conversationId IS NULL OR acl.ConversationId = @conversationId)
                AND acl.RequestId IN (
                    SELECT DISTINCT RequestId FROM AiRequestLog
                    WHERE CompanyId = @companyId AND (@restrictUserId IS NULL OR UserId = @restrictUserId))
                AND (@fromDate IS NULL OR acl.CreatedAtUtc >= @fromDate)
                AND (@toDate IS NULL OR acl.CreatedAtUtc < @toDate);",
            allParameters))
        {
            var allRows = (await multi.ReadAsync<ApiCallLogRow>()).ToList();
            var totalCount = await multi.ReadSingleAsync<int>();
            return new PagedResult<ApiCallLogRow>(allRows, totalCount, Math.Max(page, 1), PageSize);
        }
            }
}

    /// <summary>
    /// Same scoping/filters as <see cref="GetScopedAsync"/>, but unpaged (capped at
    /// <see cref="ExportMaxRows"/>) for the Export to CSV action.
    /// </summary>
    public async Task<IReadOnlyList<ApiCallLogRow>> GetScopedForExportAsync(
        Guid? requestId, Guid? conversationId, int companyId, int? restrictUserId,
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {

        if (requestId.HasValue)
        {
            var rid = requestId.Value;
            var rows = await conn.QueryAsync<ApiCallLogRow>(
                @"SELECT TOP (@maxRows) acl.* FROM ApiCallLog acl
                  WHERE acl.RequestId = @rid
                    AND acl.RequestId IN (
                        SELECT DISTINCT RequestId FROM AiRequestLog
                        WHERE CompanyId = @companyId AND (@restrictUserId IS NULL OR UserId = @restrictUserId))
                  ORDER BY acl.OperationSequenceNo ASC",
                new { rid, companyId, restrictUserId, maxRows = ExportMaxRows });
            return rows.ToList();
        }

        var allRows = await conn.QueryAsync<ApiCallLogRow>(
            @"SELECT TOP (@maxRows) acl.* FROM ApiCallLog acl
              WHERE (@conversationId IS NULL OR acl.ConversationId = @conversationId)
                AND acl.RequestId IN (
                    SELECT DISTINCT RequestId FROM AiRequestLog
                    WHERE CompanyId = @companyId AND (@restrictUserId IS NULL OR UserId = @restrictUserId))
                AND (@fromDate IS NULL OR acl.CreatedAtUtc >= @fromDate)
                AND (@toDate IS NULL OR acl.CreatedAtUtc < @toDate)
              ORDER BY acl.ApiCallLogId DESC",
            new { conversationId, companyId, restrictUserId, fromDate, toDate, maxRows = ExportMaxRows });
        return allRows.ToList();
            }
}
}
}
