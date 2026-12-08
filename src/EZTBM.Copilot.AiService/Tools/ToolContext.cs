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
/// Server-built execution context for a tool call. Constructed exclusively from the
/// authenticated UserId (see <see cref="EZTBM.Copilot.AiService.Access.UserScopeLoader"/>)
/// and passed as a separate method parameter from the LLM-controlled <c>args</c> JSON.
///
/// INVARIANT: there must be no code path where <c>args</c> can override CompanyId or scope.
/// Every tool's SQL must filter by ctx.CompanyId / ctx.Scoped*Ids — never by anything parsed
/// out of args.
/// </summary>
public class ToolContext
{
    public int CompanyId { get; }
    public int UserId { get; }
    public IReadOnlyList<string> Roles { get; }
    public IReadOnlyList<int> ScopedCostCenterIds { get; }
    public IReadOnlyList<int> ScopedServiceIds { get; }

    public ToolContext(int CompanyId, int UserId, IReadOnlyList<string> Roles, IReadOnlyList<int> ScopedCostCenterIds, IReadOnlyList<int> ScopedServiceIds)
    {
        this.CompanyId = CompanyId;
        this.UserId = UserId;
        this.Roles = Roles;
        this.ScopedCostCenterIds = ScopedCostCenterIds;
        this.ScopedServiceIds = ScopedServiceIds;
    }
}
}
