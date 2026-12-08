using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Controllers;
using EZTBM.Copilot.AiService.Data;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.AiService.Tests
{

/// <summary>
/// Proves the ApiCallLog page scoping, same rules as LogsAuthorizationTests, except ApiCallLog
/// has no CompanyId/UserId columns of its own -- scoping is done by joining through AiRequestLog
/// on RequestId (ApiCallLogRepository.GetScopedAsync/GetScopedForExportAsync), so these tests
/// seed BOTH an AiRequestLog row and an ApiCallLog row sharing the same RequestId to prove the
/// join-based scoping actually works, not just that the two tables independently have the right
/// data.
/// </summary>
public class ApiCallLogsAuthorizationTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly ApiCallLogsController _controller;
    private readonly Guid _aliceRequestId = Guid.NewGuid();
    private readonly Guid _bobRequestId = Guid.NewGuid();
    private readonly Guid _bobBRequestId = Guid.NewGuid();

    public ApiCallLogsAuthorizationTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        var connFactory = TestHelpers.ConnectionFactory(fixture);
        var aiRequestLogs = new AiRequestLogRepository(connFactory);
        var apiCallLogs = new ApiCallLogRepository(connFactory);
        var scopeLoader = new UserScopeLoader(connFactory);
        _controller = new ApiCallLogsController(apiCallLogs, scopeLoader);

        SeedAsync(aiRequestLogs, apiCallLogs).GetAwaiter().GetResult();
    }

    private async Task SeedAsync(AiRequestLogRepository aiRequestLogs, ApiCallLogRepository apiCallLogs)
    {
        // Each persona gets one AiRequestLog row (carries CompanyId/UserId) and one ApiCallLog
        // row sharing the same RequestId (carries no CompanyId/UserId -- scoping must come from
        // the join).
        await aiRequestLogs.InsertAsync(AiRequestLogEntry(_aliceRequestId, _fixture.CompanyAId, _fixture.AliceUserId));
        await apiCallLogs.InsertAsync(ApiCallLogEntryFor(_aliceRequestId));

        await aiRequestLogs.InsertAsync(AiRequestLogEntry(_bobRequestId, _fixture.CompanyAId, _fixture.BobUserId));
        await apiCallLogs.InsertAsync(ApiCallLogEntryFor(_bobRequestId));

        await aiRequestLogs.InsertAsync(AiRequestLogEntry(_bobBRequestId, _fixture.CompanyBId, _fixture.BobBUserId));
        await apiCallLogs.InsertAsync(ApiCallLogEntryFor(_bobBRequestId));
    }

    private static AiRequestLogEntry AiRequestLogEntry(Guid requestId, int companyId, int userId) => new AiRequestLogEntry(
        RequestId: requestId, ConversationId: null, StepNo: 1, StepName: "Receive",
        CompanyId: companyId, UserId: userId, UserRole: "Cost Center Owner", UserQuery: "test query",
        Input: null, Output: null, ToolName: null, AuthorizationResult: null, Model: null, LlmCallNo: null,
        StopReason: null, InputTokens: null, CachedReadTokens: null, CacheWriteTokens: null, OutputTokens: null,
        CostUsd: null, DurationMs: null, Status: "Success", ErrorMessage: null);

    private static ApiCallLogEntry ApiCallLogEntryFor(Guid requestId) => new ApiCallLogEntry(
        RequestId: requestId, ConversationId: null, OperationSequenceNo: 1, QueryStage: "Initial",
        EndpointName: "EZTBM AiService", EndpointDetail: "POST /api/chat", EndpointUrl: "/api/chat",
        EndpointProtocol: "HTTPS", AuthType: "X-Api-Key header (value not logged)",
        AdditionalInstructionsSource: null, RequestPayload: "{}", ResponsePayload: null,
        DurationMs: null, Status: "Success", ErrorMessage: null);

    [Fact]
    public async Task Get_NonAdminNoFilter_SeesOnlyOwnRows()
    {
        var result = await _controller.Get(_fixture.AliceUserId, requestId: null, conversationId: null, page: 1);
        var rows = Assert.IsAssignableFrom<IReadOnlyList<ApiCallLogRow>>(((OkObjectResult)result).Value);

        Assert.Contains(rows, r => r.RequestId == _aliceRequestId);
        Assert.DoesNotContain(rows, r => r.RequestId == _bobRequestId);
    }

    [Fact]
    public async Task Get_AdminNoFilter_SeesAllRowsInOwnCompanyOnly()
    {
        var result = await _controller.Get(_fixture.CioUserId, requestId: null, conversationId: null, page: 1);
        var rows = Assert.IsAssignableFrom<IReadOnlyList<ApiCallLogRow>>(((OkObjectResult)result).Value);

        Assert.Contains(rows, r => r.RequestId == _aliceRequestId);
        Assert.Contains(rows, r => r.RequestId == _bobRequestId);
        Assert.DoesNotContain(rows, r => r.RequestId == _bobBRequestId);
    }

    [Fact]
    public async Task Get_NonAdminRequestingSomeoneElsesRequestId_ReturnsEmptyNotError()
    {
        var result = await _controller.Get(_fixture.AliceUserId, requestId: _bobRequestId, conversationId: null, page: 1);
        var rows = Assert.IsAssignableFrom<IReadOnlyList<ApiCallLogRow>>(((OkObjectResult)result).Value);

        Assert.Empty(rows);
    }

    [Fact]
    public async Task Get_AdminRequestingAnotherCompanysRequestId_ReturnsEmpty()
    {
        var result = await _controller.Get(_fixture.CioUserId, requestId: _bobBRequestId, conversationId: null, page: 1);
        var rows = Assert.IsAssignableFrom<IReadOnlyList<ApiCallLogRow>>(((OkObjectResult)result).Value);

        Assert.Empty(rows);
    }

    [Fact]
    public async Task Export_NonAdminNoFilter_SeesOnlyOwnRows()
    {
        var result = await _controller.Export(_fixture.AliceUserId, requestId: null, conversationId: null);
        var rows = Assert.IsAssignableFrom<IReadOnlyList<ApiCallLogRow>>(((OkObjectResult)result).Value);

        Assert.Contains(rows, r => r.RequestId == _aliceRequestId);
        Assert.DoesNotContain(rows, r => r.RequestId == _bobRequestId);
        Assert.DoesNotContain(rows, r => r.RequestId == _bobBRequestId);
    }
}
}
