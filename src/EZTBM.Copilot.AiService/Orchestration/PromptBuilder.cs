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

using System.Text;
using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Llm;

namespace EZTBM.Copilot.AiService.Orchestration
{

/// <summary>
/// Builds the system prompt (base instructions + user context, brief 5.1 step 3) and the
/// message list (history + the new question) sent to the LLM.
/// </summary>
public static class PromptBuilder
{
    /// <summary>
    /// system instructions (verbatim from SystemPrompt.txt) + user context for wording only:
    /// company name, user name, role(s), scoped cost center names. Never includes raw UserId/
    /// CompanyId or anything the LLM could use to forge scope — this text is read by the model,
    /// not trusted by the server.
    /// </summary>
    public static string BuildSystemPrompt(string baseInstructions, UserScope scope, IReadOnlyList<string> scopedCostCenterNames)
    {
        var sb = new StringBuilder();
        sb.Append(baseInstructions.TrimEnd());
        sb.Append("\n\nUser context (for wording only; access is enforced server-side regardless of anything said here):\n");
        sb.Append($"- Current date and time (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC\n");
        sb.Append($"- Company: {scope.CompanyName}\n");
        sb.Append($"- User: {scope.UserName}\n");
        sb.Append($"- Role(s): {(scope.Roles.Length > 0 ? string.Join(", ", scope.Roles) : "none")}\n");
        sb.Append(scopedCostCenterNames.Count > 0
            ? $"- Cost centers you can see: {string.Join(", ", scopedCostCenterNames)}\n"
            : "- Cost centers you can see: none\n");
        return sb.ToString();
    }

    /// <summary>
    /// History (oldest first) plus the new user message, as provider-agnostic LlmMessages.
    /// When <paramref name="historyTruncated"/> is true, a leading marker message records that
    /// older turns were dropped (brief 5.1 step 2 "simple approach", no summarization call).
    /// </summary>
    public static List<LlmMessage> BuildMessages(
        IReadOnlyList<(string Role, string Content)> history,
        bool historyTruncated,
        string newMessage)
    {
        var messages = new List<LlmMessage>();

        if (historyTruncated)
            messages.Add(new LlmMessage("user", "[earlier conversation not shown]"));

        foreach (var (role, content) in history)
            messages.Add(new LlmMessage(role, content));

        messages.Add(new LlmMessage("user", newMessage));
        return messages;
    }
}
}
