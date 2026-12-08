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
/// args { cost_center?, fiscal_year_a, fiscal_year_b, group_by: none|vendor|account }.
/// Resolves scope once (same cost_center for both years), returns totals for both years,
/// abs_change, pct_change (divide-by-zero guarded), and biggest increases/decreases when grouped.
/// </summary>
public class CompareActualsPeriodsTool : ITool
{
    private readonly IDbConnectionFactory _factory;
    private readonly ActualsAuthorizationResolver _resolver;

    public CompareActualsPeriodsTool(IDbConnectionFactory factory, ActualsAuthorizationResolver resolver)
    {
        _factory = factory;
        _resolver = resolver;
    }

    public string Name => "compare_actuals_periods";
    public string Description => "Compares total actual spend between two fiscal years, optionally grouped by vendor or account.";
    public JObject JsonSchema => JsonArgs.ParseSchema(@"        {
          ""type"": ""object"",
          ""properties"": {
            ""cost_center"": { ""type"": ""string"", ""description"": ""Cost center number or name; omit to use the caller's full scope"" },
            ""fiscal_year_a"": { ""type"": ""integer"" },
            ""fiscal_year_b"": { ""type"": ""integer"" },
            ""group_by"": { ""type"": ""string"", ""enum"": [""none"", ""vendor"", ""account""], ""default"": ""none"" }
          },
          ""required"": [""fiscal_year_a"", ""fiscal_year_b""],
          ""additionalProperties"": false
        }
        ");

    public async Task<ToolResult> ExecuteAsync(ToolContext ctx, JObject args, CancellationToken ct)
    {
        var costCenterArg = args.GetOptionalString("cost_center");
        var fyA = args.GetRequiredInt("fiscal_year_a");
        var fyB = args.GetRequiredInt("fiscal_year_b");
        var groupBy = args.GetOptionalString("group_by") ?? "none";

        var auth = await _resolver.ResolveAsync(ctx, costCenterArg, ct);
        if (!auth.Authorized) return new ToolResult(false, GetActualsSummaryTool.NotAuthorizedJson);

        using (var conn = _factory.Create())
        {
        var (whereSql, pA) = ActualsAuthorizationResolver.BuildFilter(auth, ctx.CompanyId);
        pA.Add("FiscalYear", fyA);
        var totalA = await conn.ExecuteScalarAsync<decimal?>(
            $"SELECT SUM(AmountUsd) FROM Actuals WHERE {whereSql} AND FiscalYear = @FiscalYear", pA) ?? 0m;

        var (_, pB) = ActualsAuthorizationResolver.BuildFilter(auth, ctx.CompanyId);
        pB.Add("FiscalYear", fyB);
        var totalB = await conn.ExecuteScalarAsync<decimal?>(
            $"SELECT SUM(AmountUsd) FROM Actuals WHERE {whereSql} AND FiscalYear = @FiscalYear", pB) ?? 0m;

        var absChange = totalB - totalA;
        decimal? pctChange = totalA == 0m ? (decimal?)null : MoneyMath.RoundPercent(absChange / totalA);

        object breakdown = null;
        if (groupBy == "vendor" || groupBy == "account")
        {
            var groupExpr = groupBy == "account" ? "ISNULL(AccountDescription, AccountNumber)" : "ISNULL(VendorName, 'Unknown')";

            var (_, qA) = ActualsAuthorizationResolver.BuildFilter(auth, ctx.CompanyId);
            qA.Add("FiscalYear", fyA);
            var rowsA = (await conn.QueryAsync<(string Group, decimal Amount)>(
                $"SELECT {groupExpr} AS [Group], SUM(AmountUsd) AS Amount FROM Actuals WHERE {whereSql} AND FiscalYear = @FiscalYear GROUP BY {groupExpr}", qA))
                .ToDictionary(r => r.Group, r => r.Amount);

            var (_, qB) = ActualsAuthorizationResolver.BuildFilter(auth, ctx.CompanyId);
            qB.Add("FiscalYear", fyB);
            var rowsB = (await conn.QueryAsync<(string Group, decimal Amount)>(
                $"SELECT {groupExpr} AS [Group], SUM(AmountUsd) AS Amount FROM Actuals WHERE {whereSql} AND FiscalYear = @FiscalYear GROUP BY {groupExpr}", qB))
                .ToDictionary(r => r.Group, r => r.Amount);

            var keys = rowsA.Keys.Union(rowsB.Keys);
            var deltas = keys.Select(k =>
            {
                var a = rowsA.GetValueOrDefault(k, 0m);
                var b = rowsB.GetValueOrDefault(k, 0m);
                return new { group = k, amount_a = MoneyMath.RoundMoney(a), amount_b = MoneyMath.RoundMoney(b), delta = MoneyMath.RoundMoney(b - a) };
            }).ToList();

            var increases = deltas.OrderByDescending(d => d.delta).Take(5).ToList();
            var decreases = deltas.OrderBy(d => d.delta).Take(5).ToList();

            breakdown = new { biggest_increases = increases, biggest_decreases = decreases };
        }

        var payload = new
        {
            status = "ok",
            fiscal_year_a = fyA,
            fiscal_year_b = fyB,
            total_a = MoneyMath.RoundMoney(totalA),
            total_b = MoneyMath.RoundMoney(totalB),
            abs_change = MoneyMath.RoundMoney(absChange),
            pct_change = pctChange,
            group_by = groupBy,
            breakdown
        };

        return new ToolResult(true, JsonConvert.SerializeObject(payload));
            }
}
}
}
