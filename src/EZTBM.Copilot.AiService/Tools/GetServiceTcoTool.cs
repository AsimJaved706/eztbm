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
/// args { cost_center?, fiscal_year required }. Lists the services mapped to the caller's cost
/// center (or their own directly-owned services, for a Service-Owner-only caller), each with
/// its TCO, plus a grand total. A cost center the caller IS authorized for but which simply has
/// no mapped services returns an authorized empty list -- not a denial -- matching the "zero is
/// a real answer" principle already applied to Actuals/Budget.
/// </summary>
public class GetServiceTcoTool : ITool
{
    public const string NotAuthorizedJson = "{\"status\":\"not_authorized\"}";

    private readonly IDbConnectionFactory _factory;
    private readonly ServiceTcoAuthorizationResolver _resolver;

    public GetServiceTcoTool(IDbConnectionFactory factory, ServiceTcoAuthorizationResolver resolver)
    {
        _factory = factory;
        _resolver = resolver;
    }

    public string Name => "get_service_tco";
    public string Description => "Lists the services mapped to a cost center (or the caller's own owned services) for a fiscal year, each with its total cost of ownership (TCO).";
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
            var (whereSql, p) = ServiceTcoAuthorizationResolver.BuildFilter(auth, ctx.CompanyId);
            p.Add("FiscalYear", fiscalYear);
            var where = $"{whereSql} AND FiscalYear = @FiscalYear";

            var rows = (await conn.QueryAsync<(string ServiceName, string ServiceCode, string CostCenterNumber, decimal? DirectCost, decimal? LaborCost, decimal? TotalInitialCost)>(
                $@"SELECT ServiceName, ServiceCode, CostCenterNumber, DirectCost, LaborCost, TotalInitialCost
                   FROM ServiceCatalog WHERE {where}
                   ORDER BY ServiceName", p)).ToList();

            var services = rows.Select(r =>
            {
                var tco = r.TotalInitialCost ?? ((r.DirectCost ?? 0m) + (r.LaborCost ?? 0m));
                return new Dictionary<string, object>
                {
                    ["service_name"] = r.ServiceName,
                    ["service_code"] = r.ServiceCode,
                    ["cost_center"] = r.CostCenterNumber,
                    ["direct_cost"] = MoneyMath.RoundMoney(r.DirectCost ?? 0m),
                    ["labor_cost"] = MoneyMath.RoundMoney(r.LaborCost ?? 0m),
                    ["tco"] = MoneyMath.RoundMoney(tco)
                };
            }).ToList();

            var totalTco = services.Sum(s => (decimal)s["tco"]);

            var payload = new
            {
                status = "ok",
                fiscal_year = fiscalYear,
                services,
                total_tco = MoneyMath.RoundMoney(totalTco)
            };

            return new ToolResult(true, JsonConvert.SerializeObject(payload));
        }
    }
}
}
