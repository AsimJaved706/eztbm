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

using Newtonsoft.Json.Linq;

namespace EZTBM.Copilot.AiService.Llm
{

/// <summary>
/// Provider-agnostic request to an LLM. No Anthropic (or any other vendor) type leaks through
/// this shape — a second provider (e.g. GPT in a later iteration) just needs a second
/// <see cref="ILlmClient"/> implementation that maps these same records.
/// </summary>
public class LlmRequest
{
    public string SystemPrompt { get; }
    public IReadOnlyList<LlmToolDefinition> Tools { get; }
    public IReadOnlyList<LlmMessage> Messages { get; }
    public string Model { get; }
    public int MaxOutputTokens { get; }
    public double Temperature { get; }
    public bool UsePromptCaching { get; }

    public LlmRequest(string SystemPrompt, IReadOnlyList<LlmToolDefinition> Tools, IReadOnlyList<LlmMessage> Messages, string Model, int MaxOutputTokens, double Temperature, bool UsePromptCaching)
    {
        this.SystemPrompt = SystemPrompt;
        this.Tools = Tools;
        this.Messages = Messages;
        this.Model = Model;
        this.MaxOutputTokens = MaxOutputTokens;
        this.Temperature = Temperature;
        this.UsePromptCaching = UsePromptCaching;
    }
}

/// <summary>One tool definition offered to the model: name, description and JSON schema for its arguments.</summary>
public class LlmToolDefinition
{
    public string Name { get; }
    public string Description { get; }
    public JObject JsonSchema { get; }

    public LlmToolDefinition(string Name, string Description, JObject JsonSchema)
    {
        this.Name = Name;
        this.Description = Description;
        this.JsonSchema = JsonSchema;
    }
}

/// <summary>
/// One role/content turn in the conversation sent to the model.
/// - Plain text turn (user question, assistant final answer so far): Text set, the rest null.
/// - Assistant turn that issued tool calls: Role="assistant", AssistantToolCalls set (Text may
///   also carry any text the model emitted alongside the tool calls).
/// - The synthetic turn feeding tool results back to the model: Role="user", ToolResults set.
/// </summary>
public class LlmMessage
{
    public string Role { get; }
    public string Text { get; }
    public IReadOnlyList<LlmToolUse> AssistantToolCalls { get; }
    public IReadOnlyList<LlmToolResultPart> ToolResults { get; }

    public LlmMessage(string Role, string Text, IReadOnlyList<LlmToolUse> AssistantToolCalls = null, IReadOnlyList<LlmToolResultPart> ToolResults = null)
    {
        this.Role = Role;
        this.Text = Text;
        this.AssistantToolCalls = AssistantToolCalls;
        this.ToolResults = ToolResults;
    }
}

/// <summary>A single tool_result part keyed by the tool_use id the model issued.</summary>
public class LlmToolResultPart
{
    public string ToolUseId { get; }
    public string ResultJson { get; }
    public bool IsError { get; }

    public LlmToolResultPart(string ToolUseId, string ResultJson, bool IsError)
    {
        this.ToolUseId = ToolUseId;
        this.ResultJson = ResultJson;
        this.IsError = IsError;
    }
}

/// <summary>Result of one LLM call: either a final text answer, or one or more tool calls to run.</summary>
public class LlmResponse
{
    public string TextAnswer { get; }
    public IReadOnlyList<LlmToolUse> ToolCalls { get; }
    public string StopReason { get; }
    public LlmUsage Usage { get; }
    public string RawResponseJson { get; }

    public LlmResponse(string TextAnswer, IReadOnlyList<LlmToolUse> ToolCalls, string StopReason, LlmUsage Usage, string RawResponseJson)
    {
        this.TextAnswer = TextAnswer;
        this.ToolCalls = ToolCalls;
        this.StopReason = StopReason;
        this.Usage = Usage;
        this.RawResponseJson = RawResponseJson;
    }
}

/// <summary>Token usage for one LLM call, broken out for the cost-rate-card calculation.</summary>
public class LlmUsage
{
    public int InputTokens { get; }
    public int CachedReadTokens { get; }
    public int CacheWriteTokens { get; }
    public int OutputTokens { get; }

    public LlmUsage(int InputTokens, int CachedReadTokens, int CacheWriteTokens, int OutputTokens)
    {
        this.InputTokens = InputTokens;
        this.CachedReadTokens = CachedReadTokens;
        this.CacheWriteTokens = CacheWriteTokens;
        this.OutputTokens = OutputTokens;
    }
}

/// <summary>One tool invocation the model asked for, with its arguments as raw JSON.</summary>
public class LlmToolUse
{
    public string ToolUseId { get; }
    public string ToolName { get; }
    public JObject Arguments { get; }

    public LlmToolUse(string ToolUseId, string ToolName, JObject Arguments)
    {
        this.ToolUseId = ToolUseId;
        this.ToolName = ToolName;
        this.Arguments = Arguments;
    }
}
}
