using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Dapper;
using EZTBM.Copilot.AiService.Data;
using Newtonsoft.Json;

namespace EZTBM.Copilot.AiService.Tools
{

/// <summary>
/// args { cost_center?, fiscal_year required }. Returns total budgeted spend plus top 5 vendors
/// and top 5 accounts for a fiscal year, mirroring get_actuals_summary's shape exactly so the
/// model (and anyone reading the two side by side) can compare budget vs actual the same way.
/// Second data domain added per the client's explicit invitation to introduce another
/// table/entity to support more practical use cases, with the same OwnerUserId override.
/// </summary>
public class GetBudgetSummaryTool : ITool
{
    public const string NotAuthorizedJson = "{\"status\":\"not_authorized\"}";

    private readonly IDbConnectionFactory _factory;
    private readonly BudgetAuthorizationResolver _resolver;

    public GetBudgetSummaryTool(IDbConnectionFactory factory, BudgetAuthorizationResolver resolver)
    {
        _factory = factory;
        _resolver = resolver;
    }

    public string Name => "get_budget_summary";
    public string Description => "Total budgeted spend for a fiscal year, plus top 5 vendors and top 5 accounts.";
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
            var (whereSql, p) = BudgetAuthorizationResolver.BuildFilter(auth, ctx.CompanyId);
            p.Add("FiscalYear", fiscalYear);
            var where = $"{whereSql} AND FiscalYear = @FiscalYear";

            var totalRaw = await conn.ExecuteScalarAsync<decimal?>(
                $"SELECT SUM(Total) FROM Budget WHERE {where}", p) ?? 0m;
            var total = MoneyMath.RoundMoney(totalRaw);

            var recordCount = await conn.ExecuteScalarAsync<int>(
                $"SELECT COUNT(*) FROM Budget WHERE {where}", p);

            var vendorRows = (await conn.QueryAsync<(string Vendor, decimal Amount)>(
                $@"SELECT TOP 5 ISNULL(VendorName, 'Unknown') AS Vendor, SUM(Total) AS Amount
                   FROM Budget WHERE {where}
                   GROUP BY VendorName ORDER BY Amount DESC", p)).ToList();

            var accountRows = (await conn.QueryAsync<(string Account, decimal Amount)>(
                $@"SELECT TOP 5 ISNULL(AccountDescription, AccountNumber) AS Account, SUM(Total) AS Amount
                   FROM Budget WHERE {where}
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
