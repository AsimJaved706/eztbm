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

namespace EZTBM.Copilot.Web.Models
{

/// <summary>
/// Cached in session right after login (brief 4.1 / plan section 5) so the header shown on
/// every page doesn't need to round-trip the AiService on every request.
/// </summary>
public class SessionUserInfo
{
    public int CompanyId { get; set; }
    public string CompanyName { get; set; } = "";
    public int UserId { get; set; }
    public string UserName { get; set; } = "";
    public string RoleLabel { get; set; } = "";
}
}
