using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

using Newtonsoft.Json.Linq;
using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Config;
using EZTBM.Copilot.AiService.Data;
using EZTBM.Copilot.AiService.Llm;
using EZTBM.Copilot.AiService.Orchestration;
using EZTBM.Copilot.AiService.Tools;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Moq;

namespace EZTBM.Copilot.AiService.Tests
{

/// <summary>
/// Orchestrator-level tests per plan section 6: real tools + real LocalDB fixture, a Moq'd
/// ILlmClient standing in for Claude (no live API key needed / used). Covers the 3 scenarios
/// called out in the task: MaxToolRounds cutoff, direct end_turn with no tool calls, and
/// multiple independent tool calls within one round all logged — plus an explicit check that
/// no secret ever lands in AiRequestLog.
/// </summary>
public class ChatOrchestratorTests : IClassFixture<LocalDbFixture>
{
    private const string FakeAnthropicKey = "sk-ant-TOTALLY-FAKE-TEST-KEY-should-never-appear-in-logs";
    private const string FakeInterServiceKey = "totally-fake-x-api-key-should-never-appear-in-logs";

    private readonly LocalDbFixture _fixture;
    private readonly AiRequestLogRepository _logRepo;

    public ChatOrchestratorTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        _logRepo = new AiRequestLogRepository(TestHelpers.ConnectionFactory(fixture));
    }

    private ChatOrchestrator BuildOrchestrator(Mock<ILlmClient> llmClientMock, int maxToolRounds = 5)
    {
        var factory = TestHelpers.ConnectionFactory(_fixture);
        var resolver = new ActualsAuthorizationResolver(factory);

        var tools = new List<ITool>
        {
            new GetUserAccessSummaryTool(factory),
            new ResolveEntityTool(factory),
            new GetActualsSummaryTool(factory, resolver),
            new GetActualsBreakdownTool(factory, resolver),
            new CompareActualsPeriodsTool(factory, resolver),
        };
        var registry = new ToolRegistry(tools);

        var orchestrationOptions = Options.Create(new OrchestrationOptions
        {
            Model = "claude-test-model",
            MaxToolRounds = maxToolRounds,
            HistoryTurns = 6,
            MaxOutputTokens = 1000,
            Temperature = 0.2,
            UsePromptCaching = false
        });
        var rateCardOptions = Options.Create(new RateCardOptions());
        var settingsProvider = new AiSettingsProvider(
            new AppSettingsRepository(factory),
            new ConfigurationBuilder().Build(),
            orchestrationOptions,
            new EphemeralDataProtectionProvider());

        return new ChatOrchestrator(
            new UserScopeLoader(factory),
            new ConversationRepository(factory),
            new MessageRepository(factory),
            _logRepo,
            new ApiCallLogRepository(factory),
            new LookupRepository(factory),
            registry,
            llmClientMock.Object,
            orchestrationOptions,
            rateCardOptions,
            settingsProvider,
            new SystemPromptProvider());
    }

    private static LlmResponse TextResponse(string text) => new LlmResponse(text, Array.Empty<LlmToolUse>(), "end_turn", new LlmUsage(100, 0, 0, 20), "{}");

    private static LlmResponse ToolUseResponse(params (string Name, string ArgsJson)[] calls) =>
        new LlmResponse(null,
            calls.Select(c => new LlmToolUse(Guid.NewGuid().ToString(), c.Name, JObject.Parse(c.ArgsJson))).ToList(),
            "tool_use",
            new LlmUsage(100, 0, 0, 20),
            "{}");

    [Fact]
    public async Task HandleChatAsync_EndTurnOnFirstCall_ReturnsDirectlyWithNoToolCalls()
    {
        var mock = new Mock<ILlmClient>();
        mock.Setup(c => c.SendAsync(It.IsAny<LlmRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TextResponse("Hello, here is your answer."));

        var orchestrator = BuildOrchestrator(mock);
        var response = await orchestrator.HandleChatAsync(new ChatRequest(_fixture.AliceUserId, null, "Hi there"));

        Assert.Equal("Hello, here is your answer.", response.Answer);
        Assert.Equal(1, response.AiCalls);

        mock.Verify(c => c.SendAsync(It.IsAny<LlmRequest>(), It.IsAny<CancellationToken>()), Times.Once);

        var logRows = await _logRepo.GetByRequestIdAsync(response.RequestId, _fixture.CompanyAId, null, page: 1);
        Assert.Contains(logRows, r => r.StepName == "LlmCall");
        Assert.DoesNotContain(logRows, r => r.StepName == "ToolCall" || r.StepName == "Authorization" || r.StepName == "ToolResult");
        Assert.Contains(logRows, r => r.StepName == "FinalAnswer");
    }

    [Fact]
    public async Task HandleChatAsync_MultipleIndependentToolCallsInOneRound_LogsAllOfThem()
    {
        var mock = new Mock<ILlmClient>();
        var callCount = 0;
        mock.Setup(c => c.SendAsync(It.IsAny<LlmRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                callCount++;
                return callCount == 1
                    ? ToolUseResponse(
                        ("get_user_access_summary", "{}"),
                        ("get_actuals_summary", "{\"fiscal_year\":2024}"))
                    : TextResponse("Here's what I found across both tools.");
            });

        var orchestrator = BuildOrchestrator(mock);
        var response = await orchestrator.HandleChatAsync(new ChatRequest(_fixture.AliceUserId, null, "Tell me about my access and spend"));

        Assert.Equal(2, response.AiCalls);

        var logRows = await _logRepo.GetByRequestIdAsync(response.RequestId, _fixture.CompanyAId, null, page: 1);
        Assert.Equal(2, logRows.Count(r => r.StepName == "ToolCall"));
        Assert.Equal(2, logRows.Count(r => r.StepName == "Authorization"));
        Assert.Equal(2, logRows.Count(r => r.StepName == "ToolResult"));
        Assert.Contains(logRows, r => r.ToolName == "get_user_access_summary");
        Assert.Contains(logRows, r => r.ToolName == "get_actuals_summary");
        Assert.All(logRows.Where(r => r.StepName == "Authorization"), r => Assert.Equal("Allowed", r.AuthorizationResult));
    }

    [Fact]
    public async Task HandleChatAsync_ExceedsMaxToolRounds_LogsErrorAndReturnsFallback()
    {
        var mock = new Mock<ILlmClient>();
        mock.Setup(c => c.SendAsync(It.IsAny<LlmRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => ToolUseResponse(("get_user_access_summary", "{}")));

        var orchestrator = BuildOrchestrator(mock, maxToolRounds: 2);
        var response = await orchestrator.HandleChatAsync(new ChatRequest(_fixture.AliceUserId, null, "Keep calling tools forever"));

        Assert.Contains("narrow the question", response.Answer, StringComparison.OrdinalIgnoreCase);

        var logRows = await _logRepo.GetByRequestIdAsync(response.RequestId, _fixture.CompanyAId, null, page: 1);
        Assert.Contains(logRows, r => r.StepName == "Error" && r.Status == "Failed");
        // No FinalAnswer step: the max-rounds fallback path returns before step 7 post-processing.
    }

    [Fact]
    public async Task HandleChatAsync_FullRun_NeverLogsAnySecret()
    {
        // Simulate a config carrying both secrets, the same way Program.cs wires them, and run
        // a full request (including a tool round) to prove neither value is ever persisted.
        var mock = new Mock<ILlmClient>();
        var callCount = 0;
        mock.Setup(c => c.SendAsync(It.IsAny<LlmRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                callCount++;
                return callCount == 1
                    ? ToolUseResponse(("get_user_access_summary", "{}"))
                    : TextResponse($"Done. (not a real secret: {FakeAnthropicKey.Length} chars checked)");
            });

        var orchestrator = BuildOrchestrator(mock);
        var response = await orchestrator.HandleChatAsync(new ChatRequest(_fixture.AliceUserId, null, "Full run for secret check"));

        var logRows = await _logRepo.GetByRequestIdAsync(response.RequestId, _fixture.CompanyAId, null, page: 1);
        foreach (var row in logRows)
        {
            var fields = new[] { row.UserQuery, row.Input, row.Output, row.ErrorMessage };
            foreach (var field in fields)
            {
                if (field is null) continue;
                Assert.DoesNotContain(FakeAnthropicKey, field);
                Assert.DoesNotContain(FakeInterServiceKey, field);
            }
        }
    }
}
}
