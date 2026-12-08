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

namespace EZTBM.Copilot.AiService.Config
{

/// <summary>
/// USD-per-1M-token rate card used by CostCalculator. Bound from appsettings.json
/// ("RateCard" section) via IOptions&lt;RateCardOptions&gt;.
/// </summary>
public class RateCardOptions
{
    public const string SectionName = "RateCard";

    public decimal InputRate { get; set; } = 2.00m;
    public decimal CachedReadRate { get; set; } = 0.10m;
    public decimal CacheWriteRate { get; set; } = 2.50m;
    public decimal OutputRate { get; set; } = 10.00m;
}
}
