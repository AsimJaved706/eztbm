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

using EZTBM.Copilot.Web.Models;
using EZTBM.Copilot.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.Web.Controllers
{

/// <summary>Login page (brief 4.1): company dropdown -> cascading user dropdown -> session. No password, it's a PoC.</summary>
public class LoginController : Controller
{
    private readonly AiServiceClient _ai;

    public LoginController(AiServiceClient ai)
    {
        _ai = ai;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var companies = await _ai.GetCompaniesAsync(ct);
        return View(companies);
    }

    /// <summary>AJAX JSON endpoint called by the login page's own JS — the browser never calls AiService directly.</summary>
    [HttpGet]
    public async Task<IActionResult> GetUsers(int companyId, CancellationToken ct)
    {
        var users = await _ai.GetUsersAsync(companyId, ct);
        var options = users.Select(u => new UserOptionDto(u.UserId, u.Name, u.RoleLabel));
        return Json(options);
    }

    /// <summary>
    /// companyId is posted alongside userId (the cascading dropdown already knows it client-side)
    /// so SessionUserInfo can be built without a second AiService round trip to re-discover the
    /// user's company — a small, deliberate deviation from the plan's "Submit(userId)" shorthand.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int companyId, int userId, CancellationToken ct)
    {
        var companies = await _ai.GetCompaniesAsync(ct);
        var company = companies.FirstOrDefault(c => c.CompanyId == companyId);

        var users = await _ai.GetUsersAsync(companyId, ct);
        var user = users.FirstOrDefault(u => u.UserId == userId);

        if (company is null || user is null)
        {
            ModelState.AddModelError("", "Please choose a company and a user.");
            return View("Index", companies);
        }

        var info = new SessionUserInfo
        {
            CompanyId = company.CompanyId,
            CompanyName = company.Name,
            UserId = user.UserId,
            UserName = user.Name,
            RoleLabel = user.RoleLabel
        };
        HttpContext.Session.SetUserInfo(info);

        return RedirectToAction("Index", "Chat");
    }

    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        return RedirectToAction("Index");
    }

    [Route("/Login/Error")]
    public IActionResult Error()
    {
        return View("~/Views/Shared/Error.cshtml", new ErrorViewModel { RequestId = HttpContext.TraceIdentifier });
    }
}
}
