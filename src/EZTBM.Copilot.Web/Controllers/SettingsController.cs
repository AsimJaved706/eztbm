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
using EZTBM.Copilot.Web.Models;
using EZTBM.Copilot.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.Web.Controllers
{

/// <summary>
/// Settings admin screen (Settings/Usage plan section 3) -- view/update the Anthropic API key
/// and model override. CIO/TBM Admin only -- but, matching the AiService side's deliberate
/// deviation, NOT company-scoped: SessionAuthFilter/AdminAuthFilter only check that the session's
/// role label is CIO/TBM Admin, same as UsersController; the real (and here, intentionally
/// company-agnostic) enforcement is AiService's SettingsController checking scope.IsAdmin alone.
/// </summary>
[TypeFilter(typeof(SessionAuthFilter))]
[TypeFilter(typeof(AdminAuthFilter))]
public class SettingsController : Controller
{
    private readonly AiServiceClient _ai;

    public SettingsController(AiServiceClient ai)
    {
        _ai = ai;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        ViewBag.UserInfo = info;
        var settings = await _ai.GetSettingsAsync(info.UserId, ct);
        return View(settings);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(SaveSettingsRequestDto request, CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        var success = await _ai.SaveSettingsAsync(info.UserId, request, ct);

        if (!success)
            ModelState.AddModelError("", "Could not save settings.");

        TempData["SettingsSaved"] = success ? "1" : null;
        return RedirectToAction("Index");
    }
}
}
