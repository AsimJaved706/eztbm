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

using EZTBM.Copilot.Web.Filters;
using EZTBM.Copilot.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.Web.Controllers
{

/// <summary>
/// Company-wide usage dashboard (Settings/Usage plan section 3) -- CIO/TBM Admin only, own
/// company only (same model as Users/Logs). "days" is a GET query-string param (7/30/90),
/// matching the Log page's filter-via-query-string style.
/// </summary>
[TypeFilter(typeof(SessionAuthFilter))]
[TypeFilter(typeof(AdminAuthFilter))]
public class UsageController : Controller
{
    private readonly AiServiceClient _ai;

    public UsageController(AiServiceClient ai)
    {
        _ai = ai;
    }

    public async Task<IActionResult> Index(int days = 30, DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        var info = HttpContext.Session.GetUserInfo();
        var report = await _ai.GetUsageAsync(info.CompanyId, info.UserId, days, fromDate, toDate?.Date.AddDays(1), ct);

        ViewBag.UserInfo = info;
        ViewBag.Days = days;
        ViewBag.FromDate = fromDate;
        ViewBag.ToDate = toDate;
        return View(report);
    }
}
}
