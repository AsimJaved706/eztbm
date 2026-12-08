using System;
using System.Collections.Concurrent;

namespace EZTBM.Copilot.AiService.Auth
{
    /// <summary>
    /// Hand-rolled per-key fixed-window rate limiter. The built-in
    /// Microsoft.AspNetCore.RateLimiting middleware doesn't exist before .NET 7, so this
    /// reproduces the same 60-requests-per-minute-per-API-key behavior by hand. Registered as a
    /// singleton -- state must be shared across all requests for the window to mean anything.
    /// </summary>
    public class RateLimiter
    {
        private const int PermitLimit = 60;
        private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

        private class Counter
        {
            public int Count;
            public DateTime WindowStart;
        }

        private readonly ConcurrentDictionary<string, Counter> _counters = new ConcurrentDictionary<string, Counter>();

        public bool TryAcquire(string key)
        {
            var now = DateTime.UtcNow;
            var counter = _counters.GetOrAdd(key, _ => new Counter { Count = 0, WindowStart = now });

            lock (counter)
            {
                if (now - counter.WindowStart >= Window)
                {
                    counter.WindowStart = now;
                    counter.Count = 0;
                }

                if (counter.Count >= PermitLimit)
                {
                    return false;
                }

                counter.Count++;
                return true;
            }
        }
    }
}
