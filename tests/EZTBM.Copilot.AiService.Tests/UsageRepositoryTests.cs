using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

using Dapper;
using EZTBM.Copilot.AiService.Data;

namespace EZTBM.Copilot.AiService.Tests
{

/// <summary>
/// Proves UsageRepository's aggregation rules (plan section 2 of the Settings/Usage plan):
/// only StepName='LlmCall' AND Status='Success' rows count as one AI call each, scoped to
/// companyId -- non-LlmCall step rows and cross-company rows must never be counted.
/// </summary>
public class UsageRepositoryTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly UsageRepository _repo;
    private readonly AiRequestLogRepository _logs;

    public UsageRepositoryTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        var connFactory = TestHelpers.ConnectionFactory(fixture);
        _repo = new UsageRepository(connFactory);
        _logs = new AiRequestLogRepository(connFactory);

        // The fixture's AiRequestLog table is otherwise unseeded, but it's shared across every
        // test in this class (xUnit builds a fresh test-class instance per [Fact], not a fresh
        // LocalDbFixture) -- clear it first so each test's counts aren't polluted by rows an
        // earlier test in this class inserted.
        using (var conn = connFactory.Create())
        {
        conn.Execute("DELETE FROM AiRequestLog");
            }
}

    private static AiRequestLogEntry LlmCallEntry(
        int companyId, int userId, int inputTokens, int cachedTokens, int outputTokens, decimal costUsd, string status = "Success") => new AiRequestLogEntry(
        RequestId: Guid.NewGuid(), ConversationId: null, StepNo: 1, StepName: "LlmCall",
        CompanyId: companyId, UserId: userId, UserRole: "Cost Center Owner", UserQuery: "q",
        Input: null, Output: null, ToolName: null, AuthorizationResult: null, Model: "test-model",
        LlmCallNo: 1, StopReason: "end_turn",
        InputTokens: inputTokens, CachedReadTokens: cachedTokens, CacheWriteTokens: 0, OutputTokens: outputTokens,
        CostUsd: costUsd, DurationMs: 100, Status: status, ErrorMessage: null);

    private static AiRequestLogEntry NonLlmCallEntry(int companyId, int userId, string stepName) => new AiRequestLogEntry(
        RequestId: Guid.NewGuid(), ConversationId: null, StepNo: 1, StepName: stepName,
        CompanyId: companyId, UserId: userId, UserRole: "Cost Center Owner", UserQuery: "q",
        Input: null, Output: null, ToolName: null, AuthorizationResult: null, Model: null,
        LlmCallNo: null, StopReason: null,
        InputTokens: null, CachedReadTokens: null, CacheWriteTokens: null, OutputTokens: null,
        CostUsd: null, DurationMs: null, Status: "Success", ErrorMessage: null);

    [Fact]
    public async Task GetUsageAsync_AggregatesCallsTokensAndCost_ForOwnCompanyOnly()
    {
        var companyId = _fixture.CompanyAId;
        await _logs.InsertAsync(LlmCallEntry(companyId, _fixture.AliceUserId, 100, 10, 50, 0.5m));
        await _logs.InsertAsync(LlmCallEntry(companyId, _fixture.BobUserId, 200, 0, 100, 1.0m));
        // Cross-company row must never be counted into Company A's totals.
        await _logs.InsertAsync(LlmCallEntry(_fixture.CompanyBId, _fixture.BobBUserId, 9999, 0, 9999, 99m));

        var report = await _repo.GetUsageAsync(companyId, DateTime.UtcNow.AddDays(-1));

        Assert.Equal(2, report.Summary.AiCalls);
        Assert.Equal(460, report.Summary.TotalTokens); // (100+10+50) + (200+0+100)
        Assert.Equal(1.5m, report.Summary.TotalCostUsd);
        Assert.DoesNotContain(report.ByUser, u => u.UserId == _fixture.BobBUserId);
    }

    [Fact]
    public async Task GetUsageAsync_ExcludesNonLlmCallStepRows()
    {
        var companyId = _fixture.CompanyAId;
        await _logs.InsertAsync(LlmCallEntry(companyId, _fixture.AliceUserId, 100, 0, 50, 0.5m));
        await _logs.InsertAsync(NonLlmCallEntry(companyId, _fixture.AliceUserId, "Receive"));
        await _logs.InsertAsync(NonLlmCallEntry(companyId, _fixture.AliceUserId, "ToolCall"));

        var report = await _repo.GetUsageAsync(companyId, DateTime.UtcNow.AddDays(-1));

        Assert.Equal(1, report.Summary.AiCalls);
    }

    [Fact]
    public async Task GetUsageAsync_ExcludesFailedLlmCallRows()
    {
        var companyId = _fixture.CompanyAId;
        await _logs.InsertAsync(LlmCallEntry(companyId, _fixture.AliceUserId, 100, 0, 50, 0.5m));
        await _logs.InsertAsync(LlmCallEntry(companyId, _fixture.AliceUserId, 999, 0, 999, 9m, status: "Failed"));

        var report = await _repo.GetUsageAsync(companyId, DateTime.UtcNow.AddDays(-1));

        Assert.Equal(1, report.Summary.AiCalls);
        Assert.Equal(0.5m, report.Summary.TotalCostUsd);
    }

    [Fact]
    public async Task GetUsageAsync_ByUser_GroupsPerUser()
    {
        var companyId = _fixture.CompanyAId;
        await _logs.InsertAsync(LlmCallEntry(companyId, _fixture.AliceUserId, 100, 0, 50, 1m));
        await _logs.InsertAsync(LlmCallEntry(companyId, _fixture.AliceUserId, 100, 0, 50, 1m));
        await _logs.InsertAsync(LlmCallEntry(companyId, _fixture.BobUserId, 100, 0, 50, 0.5m));

        var report = await _repo.GetUsageAsync(companyId, DateTime.UtcNow.AddDays(-1));

        var alice = Assert.Single(report.ByUser, u => u.UserId == _fixture.AliceUserId);
        Assert.Equal(2, alice.AiCalls);
        Assert.Equal(2m, alice.TotalCostUsd);

        var bob = Assert.Single(report.ByUser, u => u.UserId == _fixture.BobUserId);
        Assert.Equal(1, bob.AiCalls);
    }

    [Fact]
    public async Task GetUsageAsync_ByDay_GroupsByCalendarDay()
    {
        var companyId = _fixture.CompanyAId;
        await _logs.InsertAsync(LlmCallEntry(companyId, _fixture.AliceUserId, 100, 0, 50, 1m));

        var report = await _repo.GetUsageAsync(companyId, DateTime.UtcNow.AddDays(-1));

        var today = Assert.Single(report.ByDay);
        Assert.Equal(DateTime.UtcNow.Date, today.Day.Date);
        Assert.Equal(1, today.AiCalls);
    }

    [Fact]
    public async Task GetUsageAsync_SinceUtcInFuture_ExcludesEverything()
    {
        var companyId = _fixture.CompanyAId;
        await _logs.InsertAsync(LlmCallEntry(companyId, _fixture.AliceUserId, 100, 0, 50, 1m));

        var report = await _repo.GetUsageAsync(companyId, DateTime.UtcNow.AddDays(1));

        Assert.Equal(0, report.Summary.AiCalls);
        Assert.Empty(report.ByUser);
        Assert.Empty(report.ByDay);
    }
}
}
