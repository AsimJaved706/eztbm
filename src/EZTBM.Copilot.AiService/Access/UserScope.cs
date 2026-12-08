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

using EZTBM.Copilot.AiService.Tools;

namespace EZTBM.Copilot.AiService.Access
{

/// <summary>
/// Immutable, server-resolved access profile for one user. Built from the database by
/// <see cref="UserScopeLoader"/> only — never from anything supplied by the browser/LLM.
/// </summary>
public class UserScope
{
    public int UserId { get; }
    public string UserName { get; }
    public int CompanyId { get; }
    public string CompanyName { get; }
    public string[] Roles { get; }
    public int[] ScopedCostCenterIds { get; }
    public int[] ScopedServiceIds { get; }
    public int[] ScopedBusinessUnitIds { get; }

    public UserScope(int UserId, string UserName, int CompanyId, string CompanyName, string[] Roles, int[] ScopedCostCenterIds, int[] ScopedServiceIds, int[] ScopedBusinessUnitIds)
    {
        this.UserId = UserId;
        this.UserName = UserName;
        this.CompanyId = CompanyId;
        this.CompanyName = CompanyName;
        this.Roles = Roles;
        this.ScopedCostCenterIds = ScopedCostCenterIds;
        this.ScopedServiceIds = ScopedServiceIds;
        this.ScopedBusinessUnitIds = ScopedBusinessUnitIds;
    }
    /// <summary>
    /// Projects this scope into the shape tools actually receive. BusinessUnit scope is
    /// deliberately omitted — no Iteration-1 tool uses it.
    /// </summary>
    public ToolContext ToToolContext() => new ToolContext(
        CompanyId,
        UserId,
        Roles,
        ScopedCostCenterIds,
        ScopedServiceIds);

    /// <summary>
    /// CIO/TBM Admin role gate, re-derived from the database on every call (never trusted from
    /// the client). Single source of truth reused by UserAdminController and LogsController.
    /// </summary>
    public bool IsAdmin => Roles.Contains("CIO") || Roles.Contains("TBM Admin");
}
}
