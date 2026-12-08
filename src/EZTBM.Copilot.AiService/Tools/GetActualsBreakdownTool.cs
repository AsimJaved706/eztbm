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

/// <summary>
/// args { cost_center?, fiscal_year required, group_by: vendor|account|month, top_n=10 }.
/// Returns grouped rows with share_of_total, TOP top_n, plus the grand total.
/// </summary>
public class GetActualsBreakdownTool : ITool
{
    private readonly IDbConnectionFactory _factory;
    private readonly ActualsAuthorizationResolver _resolver;

    public GetActualsBreakdownTool(IDbConnectionFactory factory, ActualsAuthorizationResolver resolver)
    {
        _factory = factory;
        _resolver = resolver;
    }

    public string Name => "get_actuals_breakdown";
    public string Description => "Grouped actual spend (by vendor, account or month) for a fiscal year, with share_of_total.";
    public JObject JsonSchema => JsonArgs.ParseSchema(@"        {
          ""type"": ""object"",
          ""properties"": {
            ""cost_center"": { ""type"": ""string"", ""description"": ""Cost center number or name; omit to use the caller's full scope"" },
            ""fiscal_year"": { ""type"": ""integer"" },
            ""group_by"": { ""type"": ""string"", ""enum"": [""vendor"", ""account"", ""month""] },
            ""top_n"": { ""type"": ""integer"", ""default"": 10 }
          },
          ""required"": [""fiscal_year"", ""group_by""],
          ""additionalProperties"": false
        }
        ");

    public async Task<ToolResult> ExecuteAsync(ToolContext ctx, JObject args, CancellationToken ct)
    {
        var costCenterArg = args.GetOptionalString("cost_center");
        var fiscalYear = args.GetRequiredInt("fiscal_year");
        var groupBy = args.GetOptionalString("group_by") ?? "vendor";
        var topN = args.GetOptionalIntOrDefault("top_n", 10);

        var auth = await _resolver.ResolveAsync(ctx, costCenterArg, ct);
        if (!auth.Authorized) return new ToolResult(false, GetActualsSummaryTool.NotAuthorizedJson);

        string groupExpr;
        if (groupBy == "account") groupExpr = "ISNULL(AccountDescription, AccountNumber)";
        else if (groupBy == "month") groupExpr = "AccountingPeriod";
        else groupExpr = "ISNULL(VendorName, 'Unknown')";

        using (var conn = _factory.Create())
        {
        var (whereSql, p) = ActualsAuthorizationResolver.BuildFilter(auth, ctx.CompanyId);
        p.Add("FiscalYear", fiscalYear);
        var where = $"{whereSql} AND FiscalYear = @FiscalYear";

        var totalRaw = await conn.ExecuteScalarAsync<decimal?>(
            $"SELECT SUM(AmountUsd) FROM Actuals WHERE {where}", p) ?? 0m;

        p.Add("TopN", topN);
        var rows = (await conn.QueryAsync<(string Group, decimal Amount)>(
            $@"SELECT TOP (@TopN) {groupExpr} AS [Group], SUM(AmountUsd) AS Amount
               FROM Actuals WHERE {where}
               GROUP BY {groupExpr} ORDER BY Amount DESC", p)).ToList();

        var payload = new
        {
            status = "ok",
            fiscal_year = fiscalYear,
            group_by = groupBy,
            total = MoneyMath.RoundMoney(totalRaw),
            rows = rows.Select(r => new
            {
                group = r.Group,
                amount = MoneyMath.RoundMoney(r.Amount),
                share_of_total = totalRaw == 0m ? 0m : MoneyMath.RoundPercent(r.Amount / totalRaw)
            })
        };

        return new ToolResult(true, JsonConvert.SerializeObject(payload));
            }
}
}
}
