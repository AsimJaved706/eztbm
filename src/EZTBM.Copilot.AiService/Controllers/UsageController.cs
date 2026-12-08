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

using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Data;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.AiService.Controllers
{

/// <summary>
/// Usage dashboard (plan section 2 of the Settings/Usage plan) -- CIO/TBM Admin only,
/// company-scoped like UserAdminController (unlike SettingsController, which is deliberately
/// not company-scoped). RequireAdminForCompanyAsync is the same pattern UserAdminController uses.
/// </summary>
[Route("api/admin/usage")]
public class UsageController : ControllerBase
{
    private readonly UsageRepository _repo;
    private readonly UserScopeLoader _scopeLoader;

    public UsageController(UsageRepository repo, UserScopeLoader scopeLoader)
    {
        _repo = repo;
        _scopeLoader = scopeLoader;
    }

    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] int companyId, [FromQuery] int requestingUserId, [FromQuery] int days = 30,
        [FromQuery] DateTime? fromDate = null, [FromQuery] DateTime? toDate = null, CancellationToken ct = default)
    {
        try
        {
            await RequireAdminForCompanyAsync(requestingUserId, companyId);

            // Explicit fromDate/toDate (date-range filter) take priority over the days selector.
            var sinceUtc = fromDate ?? DateTime.UtcNow.AddDays(-Math.Max(days, 1));
            return Ok(await _repo.GetUsageAsync(companyId, sinceUtc, toDate, ct));
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }

    private async Task<UserScope> RequireAdminForCompanyAsync(int requestingUserId, int companyId)
    {
        var scope = await _scopeLoader.LoadAsync(requestingUserId);
        if (!scope.IsAdmin || scope.CompanyId != companyId) throw new UnauthorizedAccessException();
        return scope;
    }
}
}
