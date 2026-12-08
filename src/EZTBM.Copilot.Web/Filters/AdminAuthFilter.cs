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

using EZTBM.Copilot.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EZTBM.Copilot.Web.Filters
{

/// <summary>
/// Redirects to /Chat unless the session's cached SessionUserInfo.RoleLabel contains "CIO" or
/// "TBM Admin" (plan section 3). UI convenience only -- the real enforcement is the AiService
/// side's scope.IsAdmin check (UserAdminController/LogsController), re-derived from the database
/// on every call, so a stale/forged client can't bypass anything that matters. Applied after
/// SessionAuthFilter so there's always a session to read.
/// </summary>
public class AdminAuthFilter : IAsyncActionFilter
{
    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var info = context.HttpContext.Session.GetUserInfo();
        var isAdmin = info != null && (info.RoleLabel.Contains("CIO") || info.RoleLabel.Contains("TBM Admin"));

        if (!isAdmin)
        {
            context.Result = new RedirectToActionResult("Index", "Chat", null);
            return Task.CompletedTask;
        }

        return next();
    }
}
}
