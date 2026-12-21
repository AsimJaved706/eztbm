using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Microsoft.AspNetCore.Mvc;

using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Data;
using EZTBM.Copilot.AiService.Tools;

namespace EZTBM.Copilot.AiService.Controllers
{

/// <summary>
/// Row-level Actuals export, deliberately separate from the chat/LLM path -- the chat tools
/// (get_actuals_summary/breakdown) only ever return small, pre-aggregated top-N results, so
/// "give me all 10,000+ rows" has no answer through chat. This endpoint bypasses the LLM
/// entirely: same cost_center authorization as the chat tools (ActualsAuthorizationResolver),
/// same optional min_amount/name_contains filters as get_actuals_breakdown, but unaggregated
/// raw rows, capped at ExportMaxRows as a safety bound (not a "hide data" cap -- 50,000 rows
/// covers the realistic bulk-export case; a request past that should narrow its filters).
/// </summary>
[Route("api/actuals/export")]
public class ActualsExportController : ControllerBase
{
    public const int ExportMaxRows = 50_000;

    private readonly IDbConnectionFactory _factory;
    private readonly ActualsAuthorizationResolver _resolver;
    private readonly UserScopeLoader _scopeLoader;

    public ActualsExportController(IDbConnectionFactory factory, ActualsAuthorizationResolver resolver, UserScopeLoader scopeLoader)
    {
        _factory = factory;
        _resolver = resolver;
        _scopeLoader = scopeLoader;
    }

    [HttpGet]
    public async Task<IActionResult> Export(
        [FromQuery] int requestingUserId, [FromQuery] int fiscalYear, [FromQuery] string costCenter = null,
        [FromQuery] decimal? minAmount = null, [FromQuery] string nameContains = null, CancellationToken ct = default)
    {
        var scope = await _scopeLoader.LoadAsync(requestingUserId);
        var ctx = scope.ToToolContext();

        var auth = await _resolver.ResolveAsync(ctx, costCenter, ct);
        if (!auth.Authorized) return Ok(new List<ActualsExportRow>());

        using (var conn = _factory.Create())
        {
            var (whereSql, p) = ActualsAuthorizationResolver.BuildFilter(auth, ctx.CompanyId);
            p.Add("FiscalYear", fiscalYear);
            var where = $"{whereSql} AND FiscalYear = @FiscalYear";

            if (!string.IsNullOrWhiteSpace(nameContains))
            {
                p.Add("NameFilter", $"%{nameContains.Trim()}%");
                where = $"{where} AND (VendorName LIKE @NameFilter OR AccountDescription LIKE @NameFilter OR AccountNumber LIKE @NameFilter)";
            }

            if (minAmount.HasValue)
            {
                p.Add("MinAmount", minAmount.Value);
                where = $"{where} AND AmountUsd >= @MinAmount";
            }

            p.Add("MaxRows", ExportMaxRows);
            var rows = await conn.QueryAsync<ActualsExportRow>(
                $@"SELECT TOP (@MaxRows)
                       CostCenterNumber, CostCenterName, VendorNumber, VendorName, AccountNumber, AccountDescription,
                       ExpenseDescription, SpendCategory, AccountingPeriod, FiscalYear, AmountUsd, ContractNumber,
                       ServiceCode, AllocatedService
                   FROM Actuals WHERE {where}
                   ORDER BY AccountingPeriod, VendorName", p);

            return Ok(rows.ToList());
        }
    }
}

public class ActualsExportRow
{
    public string CostCenterNumber { get; set; }
    public string CostCenterName { get; set; }
    public string VendorNumber { get; set; }
    public string VendorName { get; set; }
    public string AccountNumber { get; set; }
    public string AccountDescription { get; set; }
    public string ExpenseDescription { get; set; }
    public string SpendCategory { get; set; }
    public string AccountingPeriod { get; set; }
    public int FiscalYear { get; set; }
    public decimal AmountUsd { get; set; }
    public string ContractNumber { get; set; }
    public string ServiceCode { get; set; }
    public string AllocatedService { get; set; }
}
}
