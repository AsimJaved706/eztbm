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
using Dapper;
using EZTBM.Copilot.AiService.Data;

using Newtonsoft.Json;

namespace EZTBM.Copilot.AiService.Tools
{

/// <summary>No args. Returns the caller's own scoped cost centers + services. Always authorized.</summary>
public class GetUserAccessSummaryTool : ITool
{
    private readonly IDbConnectionFactory _factory;

    public GetUserAccessSummaryTool(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public string Name => "get_user_access_summary";
    public string Description => "Returns the cost centers and services the current user can see.";
    public JObject JsonSchema => JsonArgs.ParseSchema(@"        { ""type"": ""object"", ""properties"": {}, ""additionalProperties"": false }
        ");

    public async Task<ToolResult> ExecuteAsync(ToolContext ctx, JObject args, CancellationToken ct)
    {
        using (var conn = _factory.Create())
        {

        var costCenters = ctx.ScopedCostCenterIds.Count == 0
            ? Enumerable.Empty<(string Number, string Name)>()
            : await conn.QueryAsync<(string Number, string Name)>(
                "SELECT CostCenterNumber AS Number, CostCenterName AS Name FROM CostCenters WHERE CostCenterId IN @Ids ORDER BY CostCenterNumber",
                new { Ids = ctx.ScopedCostCenterIds });

        var services = ctx.ScopedServiceIds.Count == 0
            ? Enumerable.Empty<(string Code, string Name)>()
            : await conn.QueryAsync<(string Code, string Name)>(
                "SELECT DISTINCT ServiceCode AS Code, ServiceName AS Name FROM ServiceCatalog WHERE ServiceId IN @Ids ORDER BY ServiceCode",
                new { Ids = ctx.ScopedServiceIds });

        var payload = new
        {
            status = "ok",
            cost_centers = costCenters.Select(c => new { number = c.Number, name = c.Name }),
            services = services.Select(s => new { code = s.Code, name = s.Name })
        };

        return new ToolResult(true, JsonConvert.SerializeObject(payload));
            }
}
}
}
