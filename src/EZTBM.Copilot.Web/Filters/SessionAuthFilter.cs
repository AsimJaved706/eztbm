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

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EZTBM.Copilot.Web.Filters
{

/// <summary>
/// Redirects to /Login when Session["UserId"] is missing (brief 4.1 / plan section 5). Applied
/// to ChatController and LogController via [TypeFilter(typeof(SessionAuthFilter))] — there is no
/// real authentication in this PoC, this is purely "has the user picked themselves off the
/// login dropdown yet".
/// </summary>
public class SessionAuthFilter : IAsyncActionFilter
{
    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var userId = context.HttpContext.Session.GetInt32("UserId");
        if (userId is null)
        {
            context.Result = new RedirectToActionResult("Index", "Login", null);
            return Task.CompletedTask;
        }

        return next();
    }
}
}
