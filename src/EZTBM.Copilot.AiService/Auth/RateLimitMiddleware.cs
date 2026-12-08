using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace EZTBM.Copilot.AiService.Auth
{
    /// <summary>
    /// Applies <see cref="RateLimiter"/> to every /api/* request, keyed by the caller's
    /// X-Api-Key header. /health is exempt so monitoring/load-balancer checks never get
    /// throttled.
    /// </summary>
    public class RateLimitMiddleware
    {
        private const string HeaderName = "X-Api-Key";

        private readonly RequestDelegate _next;

        public RateLimitMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context, RateLimiter limiter)
        {
            if (!context.Request.Path.StartsWithSegments("/api"))
            {
                await _next(context);
                return;
            }

            var key = context.Request.Headers[HeaderName].ToString();
            if (string.IsNullOrEmpty(key)) key = "anonymous";

            if (!limiter.TryAcquire(key))
            {
                context.Response.StatusCode = 429;
                await context.Response.WriteAsync("Too many requests.");
                return;
            }

            await _next(context);
        }
    }
}
