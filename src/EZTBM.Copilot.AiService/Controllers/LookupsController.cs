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

using EZTBM.Copilot.AiService.Data;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.AiService.Controllers
{

/// <summary>Backs the Web app's login dropdowns (brief 4.1 / 4.4) — Web never talks to the DB directly.</summary>
public class LookupsController : ControllerBase
{
    private readonly LookupRepository _lookups;

    public LookupsController(LookupRepository lookups)
    {
        _lookups = lookups;
    }

    [HttpGet("api/companies")]
    public async Task<IActionResult> GetCompanies(CancellationToken ct)
    {
        return Ok(await _lookups.GetCompaniesAsync(ct));
    }

    [HttpGet("api/users")]
    public async Task<IActionResult> GetUsers([FromQuery] int companyId, CancellationToken ct)
    {
        return Ok(await _lookups.GetUsersAsync(companyId, ct));
    }
}
}
