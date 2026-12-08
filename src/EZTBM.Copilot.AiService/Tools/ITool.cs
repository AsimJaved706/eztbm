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

namespace EZTBM.Copilot.AiService.Tools
{

/// <summary>Result of a tool call. StatusJson is a compact JSON document the LLM will read.</summary>
public class ToolResult
{
    public bool Authorized { get; }
    public string StatusJson { get; }

    public ToolResult(bool Authorized, string StatusJson)
    {
        this.Authorized = Authorized;
        this.StatusJson = StatusJson;
    }
}

/// <summary>
/// One approved "report" the LLM may call. Implementations take ONLY business arguments from
/// <paramref name="args"/>; CompanyId and scope come exclusively from <paramref name="ctx"/>.
/// </summary>
public interface ITool
{
    string Name { get; }
    string Description { get; }
    JObject JsonSchema { get; }

    Task<ToolResult> ExecuteAsync(ToolContext ctx, JObject args, CancellationToken ct);
}
}
