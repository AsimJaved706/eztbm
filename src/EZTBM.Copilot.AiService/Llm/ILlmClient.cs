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

namespace EZTBM.Copilot.AiService.Llm
{

/// <summary>
/// Provider-agnostic LLM client. The orchestrator only ever talks to this interface, so a
/// second provider can be added later as a second implementation without touching the
/// orchestration code.
/// </summary>
public interface ILlmClient
{
    Task<LlmResponse> SendAsync(LlmRequest request, CancellationToken ct);
}

/// <summary>
/// Optional capability a provider implementation can expose so the orchestrator can log one
/// AiRequestLog row per retry attempt (brief 8: "retry up to 2 times on 429/5xx ... log each
/// attempt"). Deliberately NOT part of <see cref="ILlmClient"/> itself, since retry/attempt
/// reporting is a provider-specific transport detail, not part of the provider-agnostic
/// chat contract. A client that doesn't implement this (e.g. a test mock) simply never
/// reports per-attempt detail; the orchestrator still logs the single final LlmCall row.
/// </summary>
public interface IRetryObservableLlmClient
{
    /// <summary>attemptNo starts at 1. error is null only for a final successful attempt
    /// (which the orchestrator ignores here — it logs the full success row itself after
    /// SendAsync returns, since only then is the usage/cost known).</summary>
    Action<int, Exception> OnAttempt { get; set; }
}
}
