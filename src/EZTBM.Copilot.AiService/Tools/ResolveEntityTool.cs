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
/// args { name, type: cost_center|vendor|account|service|business_unit }. A lookup precursor,
/// not a data access step, so it is always authorized and does no scope filtering beyond
/// CompanyId. cost_center/account/service/business_unit are filtered by CompanyId. vendor is
/// filtered to vendors that appear in THIS company's Actuals, so a name match never leaks
/// cross-company vendor existence.
///
/// business_unit exists here so the model can detect a name collision between a Business Unit
/// and a Service/Cost Center (brief ambiguity case) -- it is deliberately NOT wired into any
/// cost-returning tool, since Actuals/Budget have no BusinessUnitId link. A matched business_unit
/// has no computable spend; the system prompt tells the model to say so plainly rather than
/// guess or imply zero.
/// </summary>
public class ResolveEntityTool : ITool
{
    private readonly IDbConnectionFactory _factory;

    public ResolveEntityTool(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public string Name => "resolve_entity";
    public string Description => "Finds matching cost centers, vendors, accounts, services or business units by name, within the user's company. If the name's type isn't stated by the user, call this once per relevant type (at least cost_center, service, business_unit) before answering -- a match on the first type you try does not mean it's the only match.";
    public JObject JsonSchema => JsonArgs.ParseSchema(@"        {
          ""type"": ""object"",
          ""properties"": {
            ""name"": { ""type"": ""string"", ""description"": ""Text to search for"" },
            ""type"": { ""type"": ""string"", ""enum"": [""cost_center"", ""vendor"", ""account"", ""service"", ""business_unit""] }
          },
          ""required"": [""name"", ""type""],
          ""additionalProperties"": false
        }
        ");

    public async Task<ToolResult> ExecuteAsync(ToolContext ctx, JObject args, CancellationToken ct)
    {
        var name = args.GetOptionalString("name");
        var type = args.GetOptionalString("type");

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(type))
        {
            return new ToolResult(true, JsonConvert.SerializeObject(new { status = "ok", matches = Array.Empty<object>() }));
        }

        using (var conn = _factory.Create())
        {
        var like = $"%{name.Trim()}%";

        IEnumerable<object> matches;
        if (type == "cost_center")
        {
            var rows = await conn.QueryAsync<(string Number, string NameText)>(
                @"SELECT CostCenterNumber AS Number, CostCenterName AS NameText FROM CostCenters
                  WHERE CompanyId = @CompanyId AND (CostCenterNumber LIKE @like OR CostCenterName LIKE @like)",
                new { ctx.CompanyId, like });
            matches = rows.Select(r => new { number = r.Number, name = r.NameText });
        }
        else if (type == "account")
        {
            var rows = await conn.QueryAsync<(string Number, string Description)>(
                @"SELECT AccountNumber AS Number, AccountDescription AS Description FROM Accounts
                  WHERE CompanyId = @CompanyId AND (AccountNumber LIKE @like OR AccountDescription LIKE @like)",
                new { ctx.CompanyId, like });
            matches = rows.Select(r => new { number = r.Number, name = r.Description });
        }
        else if (type == "service")
        {
            var rows = await conn.QueryAsync<(string Code, string NameText)>(
                @"SELECT DISTINCT ServiceCode AS Code, ServiceName AS NameText FROM ServiceCatalog
                  WHERE CompanyId = @CompanyId AND (ServiceCode LIKE @like OR ServiceName LIKE @like)",
                new { ctx.CompanyId, like });
            matches = rows.Select(r => new { code = r.Code, name = r.NameText });
        }
        else if (type == "business_unit")
        {
            var rows = await conn.QueryAsync<(string Number, string NameText)>(
                @"SELECT BuNumber AS Number, BuName AS NameText FROM BusinessUnits
                  WHERE CompanyId = @CompanyId AND (BuNumber LIKE @like OR BuName LIKE @like)",
                new { ctx.CompanyId, like });
            matches = rows.Select(r => new { number = r.Number, name = r.NameText });
        }
        else if (type == "vendor")
        {
            var rows = await conn.QueryAsync<(string Number, string NameText)>(
                @"SELECT DISTINCT v.VendorNumber AS Number, v.VendorName AS NameText FROM Vendors v
                  WHERE v.VendorId IN (SELECT VendorId FROM Actuals WHERE CompanyId = @CompanyId AND VendorId IS NOT NULL)
                    AND (v.VendorNumber LIKE @like OR v.VendorName LIKE @like)",
                new { ctx.CompanyId, like });
            matches = rows.Select(r => new { number = r.Number, name = r.NameText });
        }
        else
        {
            matches = Array.Empty<object>();
        }

        return new ToolResult(true, JsonConvert.SerializeObject(new { status = "ok", matches }));
            }
}
}
}
