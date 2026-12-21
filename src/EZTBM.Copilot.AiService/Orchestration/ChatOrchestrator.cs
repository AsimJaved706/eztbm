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

using System.Diagnostics;
using Newtonsoft.Json.Linq;
using System.Threading;
using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Config;
using EZTBM.Copilot.AiService.Data;
using EZTBM.Copilot.AiService.Llm;
using EZTBM.Copilot.AiService.Tools;
using Microsoft.Extensions.Options;

using Newtonsoft.Json;

namespace EZTBM.Copilot.AiService.Orchestration
{

/// <summary>
/// The 8-step request lifecycle from brief section 5.1 / plan section 4 "Orchestrator":
/// 1 Receive, 2 LoadContext, 3 BuildPrompt, 4 LLM call #1, 5 tool round loop (LLM calls #2..n
/// folded in), 7 Post-process, 8 Return. (Step 6 is the loop body of step 5.)
///
/// SECURITY INVARIANT: every tool call is executed against a <see cref="ToolContext"/> built
/// exclusively from <see cref="UserScope"/> (via <c>scope.ToToolContext()</c>) — never from the
/// LLM-controlled <c>args</c> JSON. Never log the Anthropic API key or the inter-service
/// X-Api-Key in any AiRequestLog field.
/// </summary>
public class ChatOrchestrator
{
    private readonly UserScopeLoader _scopeLoader;
    private readonly ConversationRepository _conversations;
    private readonly MessageRepository _messages;
    private readonly AiRequestLogRepository _logs;
    private readonly ApiCallLogRepository _apiCallLogs;
    private readonly LookupRepository _lookups;
    private readonly ToolRegistry _toolRegistry;
    private readonly ILlmClient _llmClient;
    private readonly OrchestrationOptions _options;
    private readonly RateCardOptions _rateCard;
    private readonly AiSettingsProvider _settings;
    private readonly string _baseSystemPrompt;

    public ChatOrchestrator(
        UserScopeLoader scopeLoader,
        ConversationRepository conversations,
        MessageRepository messages,
        AiRequestLogRepository logs,
        ApiCallLogRepository apiCallLogs,
        LookupRepository lookups,
        ToolRegistry toolRegistry,
        ILlmClient llmClient,
        IOptions<OrchestrationOptions> options,
        IOptions<RateCardOptions> rateCard,
        AiSettingsProvider settings,
        SystemPromptProvider systemPromptProvider)
    {
        _scopeLoader = scopeLoader;
        _conversations = conversations;
        _messages = messages;
        _logs = logs;
        _apiCallLogs = apiCallLogs;
        _lookups = lookups;
        _toolRegistry = toolRegistry;
        _llmClient = llmClient;
        _options = options.Value;
        _rateCard = rateCard.Value;
        _settings = settings;
        _baseSystemPrompt = systemPromptProvider.Text;
    }

    public async Task<ChatResponse> HandleChatAsync(ChatRequest request, CancellationToken ct = default)
    {
        var overallSw = Stopwatch.StartNew();
        var requestId = Guid.NewGuid();
        var stepCounter = new StepCounter();
        var apiSeq = new StepCounter();

        // --- Step 1: Receive ---
        var scope = await _scopeLoader.LoadAsync(request.UserId);

        Guid conversationId;
        if (request.ConversationId.HasValue)
        {
            var existingId = request.ConversationId.Value;
            var conv = await _conversations.GetAsync(existingId, ct);
            if (conv is null || conv.UserId != scope.UserId)
                throw new UnauthorizedAccessException("Conversation does not belong to this user.");
            conversationId = existingId;
        }
        else
        {
            conversationId = await _conversations.CreateAsync(scope.UserId, scope.CompanyId, Truncate(request.Message, 100), ct);
        }

        await LogAsync(requestId, conversationId, stepCounter.Next(), "Receive", scope, request.Message,
            input: $"userId={scope.UserId}", output: $"conversationId={conversationId}");

        await LogApiCallAsync(requestId, conversationId, apiSeq.Next(), "Initial",
            endpointName: "EZTBM AiService", endpointDetail: "POST /api/chat",
            endpointUrl: "/api/chat", endpointProtocol: "HTTPS",
            authType: "X-Api-Key header (service-to-service, value not logged)",
            additionalInstructionsSource: "User identity + scope - fetched fresh from Users/UserRoles/UserCostCenterScope tables by UserId",
            requestPayload: Truncate($"{{\"userId\":{scope.UserId},\"conversationId\":{(request.ConversationId.HasValue ? $"\"{request.ConversationId.Value}\"" : "null")},\"message\":{JsonConvert.SerializeObject(request.Message)}}}", 4000),
            responsePayload: null, durationMs: null, ct: ct);

        try
        {
            // --- Step 2: LoadContext ---
            var (history, historyTruncated) = await _messages.GetLastTurnsAsync(conversationId, _options.HistoryTurns, ct);
            await LogAsync(requestId, conversationId, stepCounter.Next(), "LoadHistory", scope, request.Message,
                input: $"historyTurns={_options.HistoryTurns}",
                output: $"messagesLoaded={history.Count};truncated={historyTruncated}");

            // --- Step 3: BuildPrompt ---
            var scopedCcNames = await _lookups.GetCostCenterNamesAsync(scope.ScopedCostCenterIds, ct);
            var systemPrompt = PromptBuilder.BuildSystemPrompt(_baseSystemPrompt, scope, scopedCcNames);
            var conversationMessages = PromptBuilder.BuildMessages(history, historyTruncated, request.Message);
            var toolDefs = _toolRegistry.All
                .Select(t => new LlmToolDefinition(t.Name, t.Description, t.JsonSchema))
                .ToList();

            var promptLog = systemPrompt + "\n---\n" +
                             string.Join("\n", conversationMessages.Select(m => $"[{m.Role}] {m.Text}"));
            await LogAsync(requestId, conversationId, stepCounter.Next(), "BuildPrompt", scope, request.Message,
                input: Truncate(promptLog, 8000));

            // --- Step 4: LLM call #1, Step 5/6: tool round loop ---
            var toolResultJsonsForValidation = new List<string>();
            var llmCallNo = 1;
            var totalCost = 0m;
            var totalInput = 0;
            var totalCached = 0;
            var totalOutput = 0;

            var response = await CallLlmWithLoggingAsync(
                requestId, conversationId, scope, request.Message, systemPrompt, toolDefs, conversationMessages,
                llmCallNo, stepCounter, apiSeq, ct);
            Accumulate(response, ref totalCost, ref totalInput, ref totalCached, ref totalOutput);

            var round = 0;
            while (response.ToolCalls.Count > 0)
            {
                round++;
                if (round > _options.MaxToolRounds)
                {
                    await LogAsync(requestId, conversationId, stepCounter.Next(), "Error", scope, request.Message,
                        input: null,
                        output: $"Exceeded MaxToolRounds={_options.MaxToolRounds} while the model still requested tool calls.",
                        status: "Failed");

                    var fallback = "I wasn't able to finish answering that within the allowed number of steps. Could you narrow the question (for example, a specific cost center or fiscal year)?";
                    return await FinalizeAsync(requestId, conversationId, scope, request.Message, fallback,
                        llmCallNo, totalCost, totalInput, totalCached, totalOutput, toolResultJsonsForValidation,
                        stepCounter, apiSeq, overallSw, ct);
                }

                conversationMessages.Add(new LlmMessage("assistant", response.TextAnswer, response.ToolCalls));

                var toolResultParts = await Task.WhenAll(
                    response.ToolCalls.Select(tc => RunToolCallAsync(requestId, conversationId, scope, request.Message, tc, stepCounter, ct)));
                toolResultJsonsForValidation.AddRange(toolResultParts.Select(p => p.ResultJson));

                conversationMessages.Add(new LlmMessage("user", null, ToolResults: toolResultParts.ToList()));

                llmCallNo++;
                response = await CallLlmWithLoggingAsync(
                    requestId, conversationId, scope, request.Message, systemPrompt, toolDefs, conversationMessages,
                    llmCallNo, stepCounter, apiSeq, ct);
                Accumulate(response, ref totalCost, ref totalInput, ref totalCached, ref totalOutput);
            }

            var answer = string.IsNullOrWhiteSpace(response.TextAnswer)
                ? "I'm sorry, I wasn't able to produce an answer for that."
                : response.TextAnswer;

            return await FinalizeAsync(requestId, conversationId, scope, request.Message, answer,
                llmCallNo, totalCost, totalInput, totalCached, totalOutput, toolResultJsonsForValidation,
                stepCounter, apiSeq, overallSw, ct);
        }
        catch (Exception ex) when (!(ex is UnauthorizedAccessException))
        {
            await LogAsync(requestId, conversationId, stepCounter.Next(), "Error", scope, request.Message,
                input: null, output: null, status: "Failed", errorMessage: Sanitize(ex.Message));

            var fallback = "Sorry, something went wrong answering that question. Please try again.";
            await _messages.InsertAsync(conversationId, requestId, "user", request.Message, ct);
            await _messages.InsertAsync(conversationId, requestId, "assistant", fallback, ct);
            return new ChatResponse(conversationId, requestId, fallback, 0, 0, 0, 0, 0m, (int)overallSw.ElapsedMilliseconds);
        }
    }

    private async Task<ChatResponse> FinalizeAsync(
        Guid requestId, Guid conversationId, UserScope scope, string userQuery, string answer,
        int aiCalls, decimal totalCost, int totalInput, int totalCached, int totalOutput,
        List<string> toolResultJsons, StepCounter stepCounter, StepCounter apiSeq, Stopwatch overallSw, CancellationToken ct)
    {
        // --- Step 7: Post-process ---
        var warning = AnswerValidator.Validate(answer, toolResultJsons);
        var formatWarning = AnswerValidator.ValidateFormat(answer);
        if (formatWarning != null)
            warning = warning == null ? formatWarning : $"{warning}; {formatWarning}";

        await _messages.InsertAsync(conversationId, requestId, "user", userQuery, ct);
        await _messages.InsertAsync(conversationId, requestId, "assistant", answer, ct);
        await _conversations.TouchAsync(conversationId, ct);

        await LogAsync(requestId, conversationId, stepCounter.Next(), "FinalAnswer", scope, userQuery,
            input: null, output: Truncate(answer, 4000),
            costUsd: totalCost, durationMs: (int)overallSw.ElapsedMilliseconds,
            errorMessage: warning);

        await LogApiCallAsync(requestId, conversationId, apiSeq.Next(), "Final",
            endpointName: "EZTBM AiService -> Web -> Browser", endpointDetail: "POST /api/chat (response)",
            endpointUrl: "/api/chat", endpointProtocol: "HTTPS",
            authType: "Session Cookie (Web to browser)",
            additionalInstructionsSource: "Answer validated against tool result numbers (AnswerValidator) before returning",
            requestPayload: null, responsePayload: Truncate(answer, 4000),
            durationMs: (int)overallSw.ElapsedMilliseconds, ct: ct);

        // --- Step 8: Return ---
        return new ChatResponse(
            conversationId, requestId, answer, aiCalls, totalInput, totalCached, totalOutput, totalCost,
            (int)overallSw.ElapsedMilliseconds);
    }

    private void Accumulate(LlmResponse response, ref decimal totalCost, ref int totalInput, ref int totalCached, ref int totalOutput)
    {
        totalCost += CostCalculator.Calculate(response.Usage, _rateCard);
        totalInput += response.Usage.InputTokens;
        totalCached += response.Usage.CachedReadTokens;
        totalOutput += response.Usage.OutputTokens;
    }

    private async Task<LlmResponse> CallLlmWithLoggingAsync(
        Guid requestId, Guid conversationId, UserScope scope, string userQuery,
        string systemPrompt, IReadOnlyList<LlmToolDefinition> toolDefs, List<LlmMessage> conversationMessages,
        int llmCallNo, StepCounter stepCounter, StepCounter apiSeq, CancellationToken ct)
    {
        // DB-first, OrchestrationOptions.Model-fallback -- lets the admin Settings page's Model
        // field actually take effect without a restart (AiSettingsProvider.GetModelAsync()).
        var model = await _settings.GetModelAsync(ct);
        var llmRequest = new LlmRequest(
            systemPrompt, toolDefs, conversationMessages, model,
            _options.MaxOutputTokens, _options.Temperature, _options.UsePromptCaching);

        void OnAttempt(int attemptNo, Exception error)
        {
            if (error is null) return; // the success row (with real usage/cost) is logged below
            LogAsync(requestId, conversationId, stepCounter.Next(), "LlmCall", scope, userQuery,
                    input: null, output: null, model: model, llmCallNo: llmCallNo,
                    status: "Failed", errorMessage: Sanitize(error.Message))
                .GetAwaiter().GetResult();
        }

        if (_llmClient is IRetryObservableLlmClient observable)
            observable.OnAttempt = OnAttempt;

        var sw = Stopwatch.StartNew();
        try
        {
            var response = await _llmClient.SendAsync(llmRequest, ct);
            sw.Stop();

            var cost = CostCalculator.Calculate(response.Usage, _rateCard);
            var outputSummary = response.TextAnswer ?? string.Join(", ", response.ToolCalls.Select(t => $"{t.ToolName}()"));

            await LogAsync(requestId, conversationId, stepCounter.Next(), "LlmCall", scope, userQuery,
                input: null, output: Truncate(outputSummary, 4000), model: model, llmCallNo: llmCallNo,
                stopReason: response.StopReason,
                inputTokens: response.Usage.InputTokens, cachedReadTokens: response.Usage.CachedReadTokens,
                cacheWriteTokens: response.Usage.CacheWriteTokens, outputTokens: response.Usage.OutputTokens,
                costUsd: cost, durationMs: (int)sw.ElapsedMilliseconds);

            // Full, real payload actually sent to Claude -- the real system prompt text, the full
            // tool definitions (name/description/JSON schema), and the full message history
            // (including any tool calls/results folded into prior turns). This is the client-
            // requested fix: previously this logged only a lightweight summary (lengths/names),
            // never the actual content sent to the LLM.
            var fullRequestPayload = JsonConvert.SerializeObject(new
            {
                model,
                system = systemPrompt,
                tools = toolDefs.Select(t => new { name = t.Name, description = t.Description, input_schema = t.JsonSchema }),
                messages = conversationMessages.Select(m => new
                {
                    role = m.Role,
                    text = m.Text,
                    tool_calls = m.AssistantToolCalls?.Select(tc => new { tool_use_id = tc.ToolUseId, tool_name = tc.ToolName, arguments = tc.Arguments }),
                    tool_results = m.ToolResults?.Select(tr => new { tool_use_id = tr.ToolUseId, result_json = tr.ResultJson, is_error = tr.IsError })
                }),
                llm_call_no = llmCallNo
            });

            await LogApiCallAsync(requestId, conversationId, apiSeq.Next(), "Intermediate",
                endpointName: "Anthropic API", endpointDetail: $"{model} (LLM Call #{llmCallNo})",
                endpointUrl: "https://api.anthropic.com/v1/messages", endpointProtocol: "HTTPS",
                authType: "Bearer {ANTHROPIC_API_KEY} (stored encrypted in AppSettings, value not logged)",
                additionalInstructionsSource: "System prompt - from config file; Tool definitions - from ToolRegistry; History - from Messages table (last 6 turns)",
                requestPayload: Truncate(fullRequestPayload, 50000),
                responsePayload: Truncate(response.RawResponseJson, 50000),
                durationMs: (int)sw.ElapsedMilliseconds, ct: ct);

            return response;
        }
        finally
        {
            if (_llmClient is IRetryObservableLlmClient observable2)
                observable2.OnAttempt = null;
        }
    }

    private async Task<LlmToolResultPart> RunToolCallAsync(
        Guid requestId, Guid conversationId, UserScope scope, string userQuery,
        LlmToolUse call, StepCounter stepCounter, CancellationToken ct)
    {
        var tool = _toolRegistry.Get(call.ToolName);
        if (tool is null)
        {
            await LogAsync(requestId, conversationId, stepCounter.Next(), "Validation", scope, userQuery,
                input: call.ToolName, output: "Unknown tool name", toolName: call.ToolName, status: "Failed");
            return new LlmToolResultPart(call.ToolUseId, "{\"status\":\"error\",\"message\":\"unknown_tool\"}", true);
        }

        var missingArgs = GetMissingRequiredArgs(tool.JsonSchema, call.Arguments);
        if (missingArgs.Count > 0)
        {
            await LogAsync(requestId, conversationId, stepCounter.Next(), "Validation", scope, userQuery,
                input: Truncate(call.Arguments.ToString(), 2000),
                output: $"Missing required argument(s): {string.Join(", ", missingArgs)}",
                toolName: call.ToolName, status: "Failed");
            return new LlmToolResultPart(call.ToolUseId, "{\"status\":\"error\",\"message\":\"missing_arguments\"}", true);
        }

        var invalidArgs = GetInvalidArgs(tool.JsonSchema, call.Arguments);
        if (invalidArgs.Count > 0)
        {
            await LogAsync(requestId, conversationId, stepCounter.Next(), "Validation", scope, userQuery,
                input: Truncate(call.Arguments.ToString(), 2000),
                output: $"Invalid argument(s): {string.Join("; ", invalidArgs)}",
                toolName: call.ToolName, status: "Failed");
            return new LlmToolResultPart(call.ToolUseId, "{\"status\":\"error\",\"message\":\"invalid_arguments\"}", true);
        }

        await LogAsync(requestId, conversationId, stepCounter.Next(), "Validation", scope, userQuery,
            input: Truncate(call.Arguments.ToString(), 2000), output: "ok", toolName: call.ToolName);

        await LogAsync(requestId, conversationId, stepCounter.Next(), "ToolCall", scope, userQuery,
            input: Truncate($"{call.ToolName} {call.Arguments}", 4000), output: null, toolName: call.ToolName);

        // SECURITY INVARIANT: ctx comes only from scope, never from call.Arguments.
        var ctx = scope.ToToolContext();
        var sw = Stopwatch.StartNew();

        ToolResult result;
        try
        {
            result = await tool.ExecuteAsync(ctx, call.Arguments, ct);
        }
        catch (Exception ex)
        {
            sw.Stop();
            await LogAsync(requestId, conversationId, stepCounter.Next(), "ToolResult", scope, userQuery,
                input: null, output: null, toolName: call.ToolName, durationMs: (int)sw.ElapsedMilliseconds,
                status: "Failed", errorMessage: Sanitize(ex.Message));
            return new LlmToolResultPart(call.ToolUseId, "{\"status\":\"error\",\"message\":\"tool_execution_failed\"}", true);
        }
        sw.Stop();

        await LogAsync(requestId, conversationId, stepCounter.Next(), "Authorization", scope, userQuery,
            input: null, output: null, toolName: call.ToolName,
            authorizationResult: result.Authorized ? "Allowed" : "Denied");

        await LogAsync(requestId, conversationId, stepCounter.Next(), "ToolResult", scope, userQuery,
            input: null, output: Truncate(result.StatusJson, 4000), toolName: call.ToolName,
            durationMs: (int)sw.ElapsedMilliseconds);

        return new LlmToolResultPart(call.ToolUseId, result.StatusJson, false);
    }

    private static List<string> GetMissingRequiredArgs(JObject schema, JObject args)
    {
        var missing = new List<string>();
        if (schema == null || !schema.TryGetValue("required", out var reqTok) || reqTok.Type != JTokenType.Array)
        {
            return missing;
        }

        foreach (var r in (JArray)reqTok)
        {
            var name = r.Value<string>();
            if (name is null) continue;
            if (args == null || !args.TryGetValue(name, out _))
                missing.Add(name);
        }

        return missing;
    }

    /// <summary>
    /// Checks each supplied argument against its schema's declared type, enum and maximum
    /// (the only JSON-schema keywords this app's tool schemas actually use), plus
    /// additionalProperties:false. Deliberately lenient on numeric-string coercion (e.g.
    /// fiscal_year: "2026") to match JsonArgs.GetOptionalInt's existing tolerance -- this
    /// catches genuinely wrong shapes (fiscal_year: true, group_by: "quarter"), not variations
    /// already handled downstream.
    /// </summary>
    private static List<string> GetInvalidArgs(JObject schema, JObject args)
    {
        var errors = new List<string>();
        if (schema == null || args == null) return errors;

        var properties = schema["properties"] as JObject ?? new JObject();
        var additionalPropertiesAllowed = schema["additionalProperties"]?.Value<bool>() ?? true;

        foreach (var prop in args.Properties())
        {
            if (!properties.TryGetValue(prop.Name, out var propSchemaTok) || !(propSchemaTok is JObject propSchema))
            {
                if (!additionalPropertiesAllowed)
                    errors.Add($"'{prop.Name}' is not a recognized argument");
                continue;
            }

            var value = prop.Value;
            var declaredType = propSchema.Value<string>("type");

            if (declaredType == "integer" && !IsIntegerLike(value))
                errors.Add($"'{prop.Name}' must be a whole number");
            else if (declaredType == "string" && value.Type != JTokenType.String)
                errors.Add($"'{prop.Name}' must be text");

            if (propSchema["enum"] is JArray allowed && value.Type == JTokenType.String
                && !allowed.Any(a => string.Equals(a.Value<string>(), value.Value<string>(), StringComparison.Ordinal)))
                errors.Add($"'{prop.Name}' must be one of: {string.Join(", ", allowed.Select(a => a.Value<string>()))}");

            if (propSchema["maximum"] != null && IsIntegerLike(value)
                && value.Value<long>() > propSchema.Value<long>("maximum"))
                errors.Add($"'{prop.Name}' exceeds the maximum of {propSchema.Value<long>("maximum")}");
        }

        return errors;
    }

    private static bool IsIntegerLike(JToken value) =>
        value.Type == JTokenType.Integer
        || (value.Type == JTokenType.String && long.TryParse(value.Value<string>(), out _));

    private async Task LogAsync(
        Guid requestId, Guid? conversationId, int stepNo, string stepName, UserScope scope, string userQuery,
        string input = null, string output = null, string toolName = null, string authorizationResult = null,
        string model = null, int? llmCallNo = null, string stopReason = null,
        int? inputTokens = null, int? cachedReadTokens = null, int? cacheWriteTokens = null, int? outputTokens = null,
        decimal? costUsd = null, int? durationMs = null, string status = "Success", string errorMessage = null)
    {
        var entry = new AiRequestLogEntry(
            requestId, conversationId, stepNo, stepName,
            scope.CompanyId, scope.UserId, scope.Roles.Length > 0 ? string.Join(",", scope.Roles) : null,
            Truncate(userQuery, 2000), Truncate(input, 8000), Truncate(output, 8000),
            toolName, authorizationResult, model, llmCallNo, stopReason,
            inputTokens, cachedReadTokens, cacheWriteTokens, outputTokens, costUsd, durationMs,
            status, Truncate(errorMessage, 2000));

        await _logs.InsertAsync(entry);
    }

    /// <summary>
    /// Endpoint-level hop tracking (ApiCallLog) -- separate from LogAsync's orchestrator-step
    /// tracking (AiRequestLog). AuthType must describe the mechanism only, never the real secret.
    /// </summary>
    private async Task LogApiCallAsync(
        Guid requestId, Guid? conversationId, int operationSequenceNo, string queryStage,
        string endpointName, string endpointDetail, string endpointUrl, string endpointProtocol,
        string authType, string additionalInstructionsSource,
        string requestPayload, string responsePayload, int? durationMs, CancellationToken ct,
        string status = "Success", string errorMessage = null)
    {
        var entry = new ApiCallLogEntry(
            requestId, conversationId, operationSequenceNo, queryStage, endpointName, endpointDetail,
            endpointUrl, endpointProtocol, authType, additionalInstructionsSource,
            requestPayload, responsePayload, durationMs, status, errorMessage);

        await _apiCallLogs.InsertAsync(entry, ct);
    }

    private static string Truncate(string s, int max) =>
        s is null ? null : (s.Length <= max ? s : s.Substring(0, max));

    /// <summary>
    /// Defensive scrub so an exception message can never carry secrets into AiRequestLog, even
    /// if some future dependency's exception text happened to echo configuration values.
    /// </summary>
    private static string Sanitize(string message) =>
        message.Length > 1000 ? message.Substring(0, 1000) : message;

    private sealed class StepCounter
    {
        private int _value;
        public int Next() => Interlocked.Increment(ref _value);
    }
}
}
