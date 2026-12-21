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
/// args { cost_center?, fiscal_year required }. Returns total actual spend plus top 5 vendors
/// and top 5 accounts, each with amount and share_of_total (rounded in code via MoneyMath).
/// </summary>
public class GetActualsSummaryTool : ITool
{
    public const string NotAuthorizedJson = "{\"status\":\"not_authorized\"}";

    private readonly IDbConnectionFactory _factory;
    private readonly ActualsAuthorizationResolver _resolver;

    public GetActualsSummaryTool(IDbConnectionFactory factory, ActualsAuthorizationResolver resolver)
    {
        _factory = factory;
        _resolver = resolver;
    }

    public string Name => "get_actuals_summary";
    public string Description => "Total actual spend for a fiscal year, plus top 5 vendors and top 5 accounts.";
    public JObject JsonSchema => JsonArgs.ParseSchema(@"        {
          ""type"": ""object"",
          ""properties"": {
            ""cost_center"": { ""type"": ""string"", ""description"": ""Cost center number or name; omit to use the caller's full scope"" },
            ""fiscal_year"": { ""type"": ""integer"" }
          },
          ""required"": [""fiscal_year""],
          ""additionalProperties"": false
        }
        ");

    public async Task<ToolResult> ExecuteAsync(ToolContext ctx, JObject args, CancellationToken ct)
    {
        var costCenterArg = args.GetOptionalString("cost_center");
        var fiscalYear = args.GetRequiredInt("fiscal_year");

        var auth = await _resolver.ResolveAsync(ctx, costCenterArg, ct);
        if (!auth.Authorized) return new ToolResult(false, NotAuthorizedJson);

        using (var conn = _factory.Create())
        {
        var (whereSql, p) = ActualsAuthorizationResolver.BuildFilter(auth, ctx.CompanyId);
        p.Add("FiscalYear", fiscalYear);
        var where = $"{whereSql} AND FiscalYear = @FiscalYear";

        var totalRaw = await conn.ExecuteScalarAsync<decimal?>(
            $"SELECT SUM(AmountUsd) FROM Actuals WHERE {where}", p) ?? 0m;
        var total = MoneyMath.RoundMoney(totalRaw);

        var recordCount = await conn.ExecuteScalarAsync<int>(
            $"SELECT COUNT(*) FROM Actuals WHERE {where}", p);

        var vendorRows = (await conn.QueryAsync<(string Vendor, decimal Amount)>(
            $@"SELECT TOP 5 ISNULL(VendorName, 'Unknown') AS Vendor, SUM(AmountUsd) AS Amount
               FROM Actuals WHERE {where}
               GROUP BY VendorName ORDER BY Amount DESC", p)).ToList();

        var accountRows = (await conn.QueryAsync<(string Account, decimal Amount)>(
            $@"SELECT TOP 5 ISNULL(AccountDescription, AccountNumber) AS Account, SUM(AmountUsd) AS Amount
               FROM Actuals WHERE {where}
               GROUP BY ISNULL(AccountDescription, AccountNumber) ORDER BY Amount DESC", p)).ToList();

        object ShareRow(string label, decimal amount, string key) => new Dictionary<string, object>
        {
            [key] = label,
            ["amount"] = MoneyMath.RoundMoney(amount),
            ["share_of_total"] = totalRaw == 0m ? 0m : MoneyMath.RoundPercent(amount / totalRaw)
        };

        var payload = new
        {
            status = "ok",
            fiscal_year = fiscalYear,
            total,
            record_count = recordCount,
            top_vendors = vendorRows.Select(v => ShareRow(v.Vendor, v.Amount, "vendor")),
            top_accounts = accountRows.Select(a => ShareRow(a.Account, a.Amount, "account"))
        };

        return new ToolResult(true, JsonConvert.SerializeObject(payload));
            }
}
}
}
