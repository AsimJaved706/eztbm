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
/// Proves the Log page scoping (plan section 2/4): non-admins see only their own request's
/// rows, admins see every request in their own company, and nobody ever sees another company's
/// rows -- a non-admin passing someone else's requestId gets an empty list, not an error and not
/// someone else's data.
/// </summary>
public class LogsAuthorizationTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly LogsController _controller;
    private readonly Guid _aliceRequestId = Guid.NewGuid();
    private readonly Guid _bobRequestId = Guid.NewGuid();
    private readonly Guid _bobBRequestId = Guid.NewGuid();

    public LogsAuthorizationTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        var connFactory = TestHelpers.ConnectionFactory(fixture);
        var logs = new AiRequestLogRepository(connFactory);
        var scopeLoader = new UserScopeLoader(connFactory);
        _controller = new LogsController(logs, scopeLoader);

        SeedLogsAsync(logs).GetAwaiter().GetResult();
    }

    private async Task SeedLogsAsync(AiRequestLogRepository logs)
    {
        await logs.InsertAsync(Entry(_aliceRequestId, _fixture.CompanyAId, _fixture.AliceUserId));
        await logs.InsertAsync(Entry(_bobRequestId, _fixture.CompanyAId, _fixture.BobUserId));
        await logs.InsertAsync(Entry(_bobBRequestId, _fixture.CompanyBId, _fixture.BobBUserId));
    }

    private static AiRequestLogEntry Entry(Guid requestId, int companyId, int userId) => new AiRequestLogEntry(
        RequestId: requestId,
        ConversationId: null,
        StepNo: 1,
        StepName: "Receive",
        CompanyId: companyId,
        UserId: userId,
        UserRole: "Cost Center Owner",
        UserQuery: "test query",
        Input: null,
        Output: null,
        ToolName: null,
        AuthorizationResult: null,
        Model: null,
        LlmCallNo: null,
        StopReason: null,
        InputTokens: null,
        CachedReadTokens: null,
        CacheWriteTokens: null,
        OutputTokens: null,
        CostUsd: null,
        DurationMs: null,
        Status: "Success",
        ErrorMessage: null);

    [Fact]
    public async Task Get_NonAdminNoFilter_SeesOnlyOwnRows()
    {
        var result = await _controller.Get(_fixture.AliceUserId, requestId: null, conversationId: null, page: 1);
        var rows = Assert.IsAssignableFrom<IReadOnlyList<AiRequestLogRow>>(((OkObjectResult)result).Value);

        Assert.All(rows, r => Assert.Equal(_fixture.AliceUserId, r.UserId));
        Assert.Contains(rows, r => r.RequestId == _aliceRequestId);
        Assert.DoesNotContain(rows, r => r.RequestId == _bobRequestId);
    }

    [Fact]
    public async Task Get_AdminNoFilter_SeesAllRowsInOwnCompanyOnly()
    {
        var result = await _controller.Get(_fixture.CioUserId, requestId: null, conversationId: null, page: 1);
        var rows = Assert.IsAssignableFrom<IReadOnlyList<AiRequestLogRow>>(((OkObjectResult)result).Value);

        Assert.Contains(rows, r => r.RequestId == _aliceRequestId);
        Assert.Contains(rows, r => r.RequestId == _bobRequestId);
        Assert.DoesNotContain(rows, r => r.RequestId == _bobBRequestId);
    }

    [Fact]
    public async Task Get_NonAdminRequestingSomeoneElsesRequestId_ReturnsEmptyNotError()
    {
        var result = await _controller.Get(_fixture.AliceUserId, requestId: _bobRequestId, conversationId: null, page: 1);
        var rows = Assert.IsAssignableFrom<IReadOnlyList<AiRequestLogRow>>(((OkObjectResult)result).Value);

        Assert.Empty(rows);
    }

    [Fact]
    public async Task Get_AdminRequestingAnotherCompanysRequestId_ReturnsEmpty()
    {
        var result = await _controller.Get(_fixture.CioUserId, requestId: _bobBRequestId, conversationId: null, page: 1);
        var rows = Assert.IsAssignableFrom<IReadOnlyList<AiRequestLogRow>>(((OkObjectResult)result).Value);

        Assert.Empty(rows);
    }

    [Fact]
    public async Task Get_OwnRequestId_NonAdminSeesIt()
    {
        var result = await _controller.Get(_fixture.AliceUserId, requestId: _aliceRequestId, conversationId: null, page: 1);
        var rows = Assert.IsAssignableFrom<IReadOnlyList<AiRequestLogRow>>(((OkObjectResult)result).Value);

        Assert.Single(rows);
    }
}
}
