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

namespace EZTBM.Copilot.AiService.Tools
{

/// <summary>
/// Shared rounding rules so every tool renders numbers the same way. The LLM never computes
/// figures itself; tools must hand back already-rounded values.
/// </summary>
public static class MoneyMath
{
    /// <summary>Rounds a money amount to whole currency units, away from zero at the midpoint.</summary>
    public static decimal RoundMoney(decimal amount) =>
        Math.Round(amount, 0, MidpointRounding.AwayFromZero);

    /// <summary>Converts a 0..1 ratio to a percentage rounded to 1 decimal place.</summary>
    public static decimal RoundPercent(decimal ratio) =>
        Math.Round(ratio * 100m, 1, MidpointRounding.AwayFromZero);
}
}
