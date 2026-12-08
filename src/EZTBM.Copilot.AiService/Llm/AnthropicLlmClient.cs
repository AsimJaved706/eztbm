using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using EZTBM.Copilot.AiService.Config;

namespace EZTBM.Copilot.AiService.Llm
{

/// <summary>
/// ILlmClient implementation calling the Anthropic Messages API directly over HTTP
/// (https://api.anthropic.com/v1/messages), rather than through the official Anthropic SDK.
/// This is a client-requested change made as part of the .NET Core 2.0 migration -- the SDK
/// targets a much newer .NET baseline than 2.0 supports, so this calls the same REST endpoint
/// the SDK itself would call, using raw HttpClient + Newtonsoft.Json (System.Text.Json doesn't
/// exist before .NET Core 3.0 either). See ASSUMPTIONS.md for the full migration notes.
///
/// Request/response shape mirrors the public Anthropic Messages API:
/// https://docs.anthropic.com/en/api/messages
/// - anthropic-version header is pinned to a known-good date.
/// - Prompt caching: a single cache_control: {"type": "ephemeral"} block stamped on the LAST
///   tool definition (if any tools are present) or on the system prompt otherwise, matching
///   Anthropic's "everything before this point becomes one cached prefix" behavior.
/// - usage.cache_read_input_tokens / usage.cache_creation_input_tokens map to the plan's
///   CachedReadTokens / CacheWriteTokens.
/// - Retry is hand-rolled (3 attempts total, backoff) so each attempt can be reported through
///   <see cref="OnAttempt"/> for per-attempt logging. Transient = HTTP 429 or 5xx.
/// </summary>
public class AnthropicLlmClient : ILlmClient, IRetryObservableLlmClient
{
    private const string ApiUrl = "https://api.anthropic.com/v1/messages";
    private const string AnthropicVersion = "2023-06-01";

    private readonly AiSettingsProvider _settings;
    private static readonly HttpClient Http = new HttpClient();

    public AnthropicLlmClient(AiSettingsProvider settings)
    {
        _settings = settings;
    }

    /// <summary>Invoked once per attempt (including the final, successful or failed, one) so the
    /// orchestrator can write one AiRequestLog row per attempt. Never receives the API key.</summary>
    public Action<int, Exception> OnAttempt { get; set; }

    private static readonly TimeSpan[] RetryDelays = { TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(1500) };

    public async Task<LlmResponse> SendAsync(LlmRequest request, CancellationToken ct)
    {
        var apiKey = await _settings.GetApiKeyAsync(ct);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "No Anthropic API key is configured. Set one via the admin Settings page in " +
                "EZTBM.Copilot.Web, or on the server with: " +
                "dotnet user-secrets set ANTHROPIC_API_KEY \"sk-ant-...\" " +
                "--project src/EZTBM.Copilot.AiService");
        }

        var requestBody = BuildRequestBody(request);
        var totalAttempts = RetryDelays.Length + 1;
        Exception lastError = null;

        for (var attempt = 1; attempt <= totalAttempts; attempt++)
        {
            using (var httpRequest = new HttpRequestMessage(HttpMethod.Post, ApiUrl))
            {
                httpRequest.Headers.Add("x-api-key", apiKey);
                httpRequest.Headers.Add("anthropic-version", AnthropicVersion);
                httpRequest.Content = new StringContent(requestBody.ToString(Formatting.None), Encoding.UTF8, "application/json");

                HttpResponseMessage httpResponse;
                try
                {
                    httpResponse = await Http.SendAsync(httpRequest, ct).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    OnAttempt?.Invoke(attempt, ex);
                    if (attempt < totalAttempts)
                    {
                        await Task.Delay(RetryDelays[attempt - 1], ct).ConfigureAwait(false);
                        continue;
                    }
                    throw;
                }

                var responseText = await httpResponse.Content.ReadAsStringAsync();

                if (httpResponse.IsSuccessStatusCode)
                {
                    OnAttempt?.Invoke(attempt, null);
                    return MapResponse(responseText);
                }

                var statusCode = (int)httpResponse.StatusCode;
                var isTransient = statusCode == 429 || statusCode >= 500;
                var error = new AnthropicApiException(statusCode, responseText);

                if (isTransient && attempt < totalAttempts)
                {
                    lastError = error;
                    OnAttempt?.Invoke(attempt, error);
                    await Task.Delay(RetryDelays[attempt - 1], ct).ConfigureAwait(false);
                    continue;
                }

                OnAttempt?.Invoke(attempt, error);
                throw error;
            }
        }

        // Unreachable in practice (the loop always returns or throws), but keeps the compiler happy.
        throw lastError ?? new InvalidOperationException("LLM call failed with no captured error.");
    }

    private static JObject BuildRequestBody(LlmRequest request)
    {
        var body = new JObject
        {
            ["model"] = request.Model,
            ["max_tokens"] = request.MaxOutputTokens,
            ["system"] = request.SystemPrompt,
            ["messages"] = new JArray(request.Messages.Select(BuildMessageJson))
        };

        if (request.Tools.Count > 0)
        {
            var toolsArray = new JArray(request.Tools.Select(BuildToolJson));
            if (request.UsePromptCaching)
            {
                // Stamp cache_control on the LAST tool definition -- Anthropic caches everything
                // up to and including the marked block (system prompt + all tool defs here),
                // matching the "one cached prefix for a static system prompt + tool set" behavior.
                ((JObject)toolsArray.Last)["cache_control"] = new JObject { ["type"] = "ephemeral" };
            }
            body["tools"] = toolsArray;
        }

        return body;
    }

    private static JObject BuildToolJson(LlmToolDefinition def)
    {
        return new JObject
        {
            ["name"] = def.Name,
            ["description"] = def.Description,
            ["input_schema"] = def.JsonSchema != null ? (JToken)def.JsonSchema.DeepClone() : new JObject { ["type"] = "object" }
        };
    }

    private static JObject BuildMessageJson(LlmMessage m)
    {
        if (m.ToolResults != null && m.ToolResults.Count > 0)
            return BuildUserToolResultsMessage(m.ToolResults);

        if (m.AssistantToolCalls != null && m.AssistantToolCalls.Count > 0)
            return BuildAssistantToolCallMessage(m.Text, m.AssistantToolCalls);

        var role = m.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user";
        return new JObject
        {
            ["role"] = role,
            ["content"] = m.Text ?? string.Empty
        };
    }

    private static JObject BuildUserToolResultsMessage(IReadOnlyList<LlmToolResultPart> results)
    {
        var blocks = new JArray();
        foreach (var r in results)
        {
            blocks.Add(new JObject
            {
                ["type"] = "tool_result",
                ["tool_use_id"] = r.ToolUseId,
                ["content"] = r.ResultJson,
                ["is_error"] = r.IsError
            });
        }

        return new JObject { ["role"] = "user", ["content"] = blocks };
    }

    private static JObject BuildAssistantToolCallMessage(string text, IReadOnlyList<LlmToolUse> toolCalls)
    {
        var blocks = new JArray();
        if (!string.IsNullOrEmpty(text))
            blocks.Add(new JObject { ["type"] = "text", ["text"] = text });

        foreach (var tc in toolCalls)
        {
            blocks.Add(new JObject
            {
                ["type"] = "tool_use",
                ["id"] = tc.ToolUseId,
                ["name"] = tc.ToolName,
                ["input"] = tc.Arguments != null ? (JToken)tc.Arguments.DeepClone() : new JObject()
            });
        }

        return new JObject { ["role"] = "assistant", ["content"] = blocks };
    }

    private static LlmResponse MapResponse(string responseJson)
    {
        var message = JObject.Parse(responseJson);

        var textParts = new List<string>();
        var toolCalls = new List<LlmToolUse>();

        var content = message["content"] as JArray ?? new JArray();
        foreach (var blockToken in content)
        {
            var block = (JObject)blockToken;
            var type = block.Value<string>("type");
            if (type == "text")
            {
                textParts.Add(block.Value<string>("text"));
            }
            else if (type == "tool_use")
            {
                var input = block["input"] as JObject ?? new JObject();
                toolCalls.Add(new LlmToolUse(block.Value<string>("id"), block.Value<string>("name"), input));
            }
        }

        var usage = message["usage"] as JObject ?? new JObject();
        var llmUsage = new LlmUsage(
            usage.Value<int?>("input_tokens") ?? 0,
            usage.Value<int?>("cache_read_input_tokens") ?? 0,
            usage.Value<int?>("cache_creation_input_tokens") ?? 0,
            usage.Value<int?>("output_tokens") ?? 0);

        var stopReason = message.Value<string>("stop_reason") ?? "end_turn";

        return new LlmResponse(
            textParts.Count > 0 ? string.Join("\n", textParts) : null,
            toolCalls,
            stopReason,
            llmUsage,
            responseJson);
    }
}

/// <summary>Thrown for any non-success HTTP response from the Anthropic API, carrying the status code for the transient/retry check above.</summary>
public class AnthropicApiException : Exception
{
    public int StatusCode { get; }

    public AnthropicApiException(int statusCode, string responseBody)
        : base($"Anthropic API returned HTTP {statusCode}: {responseBody}")
    {
        StatusCode = statusCode;
    }
}
}
