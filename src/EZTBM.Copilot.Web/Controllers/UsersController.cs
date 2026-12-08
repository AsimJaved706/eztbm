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
/// Users admin screen (plan section 3) -- create/edit/deactivate users, their roles, and their
/// cost-center/service/business-unit scope. CIO/TBM Admin only, own company only: SessionAuthFilter
/// requires a logged-in session, AdminAuthFilter additionally requires the admin role label --
/// both are UI convenience, the real enforcement is AiService's scope.IsAdmin check.
/// </summary>
[TypeFilter(typeof(SessionAuthFilter))]
[TypeFilter(typeof(AdminAuthFilter))]
public class UsersController : Controller
{
    private readonly AiServiceClient _ai;

    public UsersController(AiServiceClient ai)
    {
        _ai = ai;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        var users = await _ai.GetAdminUsersAsync(info.CompanyId, info.UserId, ct);
        ViewBag.UserInfo = info;
        return View(users);
    }

    public async Task<IActionResult> Create(CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        ViewBag.UserInfo = info;
        ViewBag.ReferenceData = await _ai.GetReferenceDataAsync(info.CompanyId, info.UserId, ct);
        ViewBag.Selected = new SaveUserRequestDto("", Array.Empty<string>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>());
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(SaveUserRequestDto request, CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        var (success, error, _) = await _ai.CreateUserAsync(info.CompanyId, info.UserId, Normalize(request), ct);

        if (!success)
        {
            ModelState.AddModelError("", error ?? "Could not create the user.");
            ViewBag.UserInfo = info;
            ViewBag.ReferenceData = await _ai.GetReferenceDataAsync(info.CompanyId, info.UserId, ct);
            ViewBag.Selected = request;
            return View(request);
        }

        return RedirectToAction("Index");
    }

    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        var users = await _ai.GetAdminUsersAsync(info.CompanyId, info.UserId, ct);
        var user = users.FirstOrDefault(u => u.UserId == id);
        if (user is null) return NotFound();

        ViewBag.UserInfo = info;
        ViewBag.ReferenceData = await _ai.GetReferenceDataAsync(info.CompanyId, info.UserId, ct);
        ViewBag.Selected = new SaveUserRequestDto(user.Name, user.Roles, user.CostCenterIds, user.ServiceIds, user.BusinessUnitIds);
        ViewBag.UserId = id;
        ViewBag.IsActive = user.IsActive;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, SaveUserRequestDto request, CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        var (success, error, _) = await _ai.UpdateUserAsync(id, info.UserId, Normalize(request), ct);

        if (!success)
        {
            ModelState.AddModelError("", error ?? "Could not update the user.");
            ViewBag.UserInfo = info;
            ViewBag.ReferenceData = await _ai.GetReferenceDataAsync(info.CompanyId, info.UserId, ct);
            ViewBag.Selected = request;
            ViewBag.UserId = id;
            return View(request);
        }

        return RedirectToAction("Index");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(int id, bool isActive, CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        await _ai.SetUserActiveAsync(id, info.UserId, isActive, ct);
        return RedirectToAction("Index");
    }

    /// <summary>Checkbox lists post "" or nulls when nothing is ticked; collapse those to empty arrays.</summary>
    private static SaveUserRequestDto Normalize(SaveUserRequestDto request) => new SaveUserRequestDto(
        request.Name?.Trim() ?? "",
        request.Roles ?? Array.Empty<string>(),
        request.CostCenterIds ?? Array.Empty<int>(),
        request.ServiceIds ?? Array.Empty<int>(),
        request.BusinessUnitIds ?? Array.Empty<int>());
}
}
