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

namespace EZTBM.Copilot.AiService.Orchestration
{

/// <summary>Body of POST /api/chat (brief 4.4).</summary>
public class ChatRequest
{
    public int UserId { get; }
    public Guid? ConversationId { get; }
    public string Message { get; }

    public ChatRequest(int UserId, Guid? ConversationId, string Message)
    {
        this.UserId = UserId;
        this.ConversationId = ConversationId;
        this.Message = Message;
    }
}

/// <summary>Response of POST /api/chat (brief 4.4) — plan's 8th and final orchestrator step.</summary>
public class ChatResponse
{
    public Guid ConversationId { get; }
    public Guid RequestId { get; }
    public string Answer { get; }
    public int AiCalls { get; }
    public int InputTokens { get; }
    public int CachedTokens { get; }
    public int OutputTokens { get; }
    public decimal CostUsd { get; }
    public int DurationMs { get; }

    public ChatResponse(Guid ConversationId, Guid RequestId, string Answer, int AiCalls, int InputTokens, int CachedTokens, int OutputTokens, decimal CostUsd, int DurationMs)
    {
        this.ConversationId = ConversationId;
        this.RequestId = RequestId;
        this.Answer = Answer;
        this.AiCalls = AiCalls;
        this.InputTokens = InputTokens;
        this.CachedTokens = CachedTokens;
        this.OutputTokens = OutputTokens;
        this.CostUsd = CostUsd;
        this.DurationMs = DurationMs;
    }
}
}
