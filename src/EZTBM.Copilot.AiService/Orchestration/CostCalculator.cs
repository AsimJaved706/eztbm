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

using EZTBM.Copilot.AiService.Config;
using EZTBM.Copilot.AiService.Llm;

namespace EZTBM.Copilot.AiService.Orchestration
{

/// <summary>Exact formula from the plan (section 4.5) / brief (section 5.5).</summary>
public static class CostCalculator
{
    public static decimal Calculate(LlmUsage usage, RateCardOptions rates) =>
        (usage.InputTokens * rates.InputRate
         + usage.CachedReadTokens * rates.CachedReadRate
         + usage.CacheWriteTokens * rates.CacheWriteRate
         + usage.OutputTokens * rates.OutputRate) / 1_000_000m;
}
}
