using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;

using EZTBM.Copilot.Web.Filters;
using EZTBM.Copilot.Web.Services;

namespace EZTBM.Copilot.Web.Controllers
{

/// <summary>
/// Bulk row-level Actuals export -- the chat tools only ever return small, pre-aggregated
/// summaries (top 5/10/50), so this is the one place a user can get the full, unaggregated data
/// behind a cost center/fiscal year (10,000+ rows if that's genuinely how much exists), with the
/// same authorization as the chat tools. Deliberately a separate page, not a chat feature -- it
/// bypasses the LLM entirely.
/// </summary>
[TypeFilter(typeof(SessionAuthFilter))]
public class ActualsExportController : Controller
{
    private readonly AiServiceClient _ai;

    public ActualsExportController(AiServiceClient ai)
    {
        _ai = ai;
    }

    public IActionResult Index()
    {
        ViewBag.UserInfo = HttpContext.Session.GetUserInfo();
        return View();
    }

    public async Task<IActionResult> Export(int fiscalYear, string costCenter, decimal? minAmount, string nameContains, CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        var rows = await _ai.GetActualsExportAsync(info.UserId, fiscalYear, costCenter, minAmount, nameContains, ct);

        var headers = new[]
        {
            "CostCenterNumber", "CostCenterName", "VendorNumber", "VendorName", "AccountNumber", "AccountDescription",
            "ExpenseDescription", "SpendCategory", "AccountingPeriod", "FiscalYear", "AmountUsd", "ContractNumber",
            "ServiceCode", "AllocatedService"
        };
        var csvRows = rows.Select(r => (IReadOnlyList<object>)new object[]
        {
            r.CostCenterNumber, r.CostCenterName, r.VendorNumber, r.VendorName, r.AccountNumber, r.AccountDescription,
            r.ExpenseDescription, r.SpendCategory, r.AccountingPeriod, r.FiscalYear, r.AmountUsd, r.ContractNumber,
            r.ServiceCode, r.AllocatedService
        });

        var csvBytes = CsvWriter.Write(headers, csvRows);
        return File(csvBytes, "text/csv", $"Actuals_FY{fiscalYear}.csv");
    }
}
}
