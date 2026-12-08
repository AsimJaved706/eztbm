using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace EZTBM.Copilot.AiService.Auth
{
    /// <summary>
    /// Last-resort safety net. Individual controllers catch the specific exceptions they expect
    /// (UnauthorizedAccessException, "not found"), but several were missing a catch-all -- a
    /// genuinely unexpected exception (e.g. the Data Protection CryptographicException that
    /// surfaced in production after the .NET Core 2.0 migration) would otherwise propagate past
    /// every controller with no consistent response shape and no server-side record of what broke.
    /// Returns a plain JSON error (consistent with every other endpoint's contract) instead of
    /// whatever Kestrel's bare default happens to produce, and always logs the real exception
    /// server-side so it shows up somewhere even if nobody was watching a terminal at the time.
    /// </summary>
    public class GlobalExceptionMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<GlobalExceptionMiddleware> _logger;

        public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled exception processing {Method} {Path}", context.Request.Method, context.Request.Path);

                if (!context.Response.HasStarted)
                {
                    context.Response.Clear();
                    context.Response.StatusCode = 500;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync(JsonConvert.SerializeObject(new
                    {
                        error = "An unexpected error occurred processing this request."
                    }));
                }
            }
        }
    }
}
