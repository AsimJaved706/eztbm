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

namespace EZTBM.Copilot.AiService.Config
{

/// <summary>
/// Orchestrator tuning knobs. Bound from appsettings.json ("Orchestration" section) via
/// IOptions&lt;OrchestrationOptions&gt;.
/// </summary>
public class OrchestrationOptions
{
    public const string SectionName = "Orchestration";

    /// <summary>Model id passed to the LLM client. Brief's stated default is a placeholder id.</summary>
    public string Model { get; set; } = "claude-sonnet-5";

    /// <summary>Maximum tool-call rounds before the orchestrator returns a polite fallback (brief 5.1 step 6).</summary>
    public int MaxToolRounds { get; set; } = 5;

    /// <summary>Number of most-recent conversation turns (user+assistant pairs) to include verbatim.</summary>
    public int HistoryTurns { get; set; } = 6;

    public int MaxOutputTokens { get; set; } = 1000;

    /// <summary>Hard cap on an incoming user message's length (characters). Guards against
    /// pasted-in bulk text/JSON blobs driving up input tokens and cost on a single call.</summary>
    public int MaxMessageLength { get; set; } = 4000;

    public double Temperature { get; set; } = 0.2;

    public bool UsePromptCaching { get; set; } = true;
}
}
