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

using Dapper;
using EZTBM.Copilot.AiService.Data;

namespace EZTBM.Copilot.AiService.Tools
{

public enum ActualsFilterMode { CostCenter, ServiceCode }

/// <summary>
/// Authorization decision for an Actuals-querying tool. When <see cref="Authorized"/> is false,
/// callers must emit the uniform not_authorized shape and nothing else.
///
/// <see cref="OwnerOverrideUserId"/> implements the client's record-level permission requirement:
/// a user can see a specific Actuals row even outside their cost-center/service scope if they are
/// personally the row's OwnerUser. When <see cref="RestrictToOwnedOnly"/> is true, the override is
/// AND'd onto the base filter (used when a specific out-of-scope cost center was requested — the
/// caller only sees their own records within that one cost center, not their whole company-wide
/// scope). When false, the override is OR'd on (used for the "no cost_center given" / "use my full
/// scope" path, so owned records anywhere in the company are included alongside normal scope).
/// </summary>
public class ActualsAuthorization
{
    public bool Authorized { get; }
    public ActualsFilterMode Mode { get; }
    public IReadOnlyList<int> CostCenterIds { get; }
    public IReadOnlyList<string> ServiceCodes { get; }
    public int? OwnerOverrideUserId { get; }
    public bool RestrictToOwnedOnly { get; }

    public ActualsAuthorization(bool Authorized, ActualsFilterMode Mode, IReadOnlyList<int> CostCenterIds, IReadOnlyList<string> ServiceCodes, int? OwnerOverrideUserId = null, bool RestrictToOwnedOnly = false)
    {
        this.Authorized = Authorized;
        this.Mode = Mode;
        this.CostCenterIds = CostCenterIds;
        this.ServiceCodes = ServiceCodes;
        this.OwnerOverrideUserId = OwnerOverrideUserId;
        this.RestrictToOwnedOnly = RestrictToOwnedOnly;
    }
    public static readonly ActualsAuthorization Denied = new ActualsAuthorization(false, ActualsFilterMode.CostCenter, Array.Empty<int>(), Array.Empty<string>());
}

/// <summary>
/// Shared logic for the 3 Actuals-querying tools (get_actuals_summary, get_actuals_breakdown,
/// compare_actuals_periods). Resolves an optional business "cost_center" argument plus the
/// caller's role-based scope (brief 3.4 / 5.2) into an authorized filter, or denies.
///
/// Rules:
/// - cost_center given: resolve within ctx.CompanyId (by number or name). Not found -> denied
///   (same shape as out-of-scope, no existence leak). Found and in ctx.ScopedCostCenterIds (or
///   caller has a full-company role) -> full access to that cost center. Found but NOT in scope
///   -> record-level override check: if the caller owns at least one Actuals row in that specific
///   cost center (OwnerUserId = caller), they see only their own rows there; otherwise denied.
/// - cost_center omitted: use ctx.ScopedCostCenterIds (or, for Service-Owner-only callers, their
///   owned ServiceCodes) OR'd with any record they personally own anywhere in the company. Empty
///   scope AND zero owned records -> denied. This also means a Business Unit Owner (previously
///   always denied -- they have no Cost-Center-Owner/CIO/Admin/Service-Owner role) now sees any
///   record they personally own, even though they still have no scope-based access.
/// - CIO / TBM Admin -> full company access regardless of individual scope rows (the owner
///   override is moot for them, they already see everything).
/// </summary>
public class ActualsAuthorizationResolver
{
    private readonly IDbConnectionFactory _factory;

    public ActualsAuthorizationResolver(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<ActualsAuthorization> ResolveAsync(ToolContext ctx, string costCenterArg, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {

        bool hasFullCompanyAccess = ctx.Roles.Any(r => r == "CIO" || r == "TBM Admin");
        bool hasCostCenterOwnerRole = ctx.Roles.Contains("Cost Center Owner");
        bool hasServiceOwnerRole = ctx.Roles.Contains("Service Owner");
        bool serviceOwnerOnly = hasServiceOwnerRole && !hasFullCompanyAccess && !hasCostCenterOwnerRole;

        if (!string.IsNullOrWhiteSpace(costCenterArg))
        {
            var ccId = await ResolveCostCenterIdAsync(conn, ctx.CompanyId, costCenterArg);
            if (ccId is null) return ActualsAuthorization.Denied;

            if (hasFullCompanyAccess || ctx.ScopedCostCenterIds.Contains(ccId.Value))
                return new ActualsAuthorization(true, ActualsFilterMode.CostCenter, new[] { ccId.Value }, Array.Empty<string>());

            // Out of scope for this specific cost center -- record-level override: do they own
            // at least one row here? If not, deny exactly as before (no existence leak).
            var ownsAnyHere = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM Actuals WHERE CompanyId = @CompanyId AND CostCenterId = @CcId AND OwnerUserId = @UserId",
                new { ctx.CompanyId, CcId = ccId.Value, ctx.UserId }) > 0;

            if (!ownsAnyHere) return ActualsAuthorization.Denied;

            return new ActualsAuthorization(true, ActualsFilterMode.CostCenter, new[] { ccId.Value }, Array.Empty<string>(),
                OwnerOverrideUserId: ctx.UserId, RestrictToOwnedOnly: true);
        }

        if (hasFullCompanyAccess)
        {
            var allIds = (await conn.QueryAsync<int>(
                "SELECT CostCenterId FROM CostCenters WHERE CompanyId = @CompanyId",
                new { ctx.CompanyId })).ToList();
            return new ActualsAuthorization(true, ActualsFilterMode.CostCenter, allIds, Array.Empty<string>());
        }

        if (serviceOwnerOnly)
        {
            var codes = ctx.ScopedServiceIds.Count == 0
                ? new List<string>()
                : (await conn.QueryAsync<string>(
                    "SELECT DISTINCT ServiceCode FROM ServiceCatalog WHERE ServiceId IN @Ids",
                    new { Ids = ctx.ScopedServiceIds })).ToList();

            if (codes.Count > 0)
                return new ActualsAuthorization(true, ActualsFilterMode.ServiceCode, Array.Empty<int>(), codes,
                    OwnerOverrideUserId: ctx.UserId);

            // No service scope at all -- fall through to the owned-records-only check below
            // rather than denying outright, same as the Cost-Center-scoped path.
            return await OwnedRecordsOnlyOrDeniedAsync(conn, ctx);
        }

        // Default path: Cost Center Owner (and anyone else) scoped by their own cost centers,
        // plus any record they personally own anywhere in the company. Business Unit Owner-only
        // users land here with an empty ScopedCostCenterIds (they are never written into
        // UserCostCenterScope), so they fall through to the owned-records-only check too.
        if (ctx.ScopedCostCenterIds.Count > 0)
            return new ActualsAuthorization(true, ActualsFilterMode.CostCenter, ctx.ScopedCostCenterIds.ToList(), Array.Empty<string>(),
                OwnerOverrideUserId: ctx.UserId);

        return await OwnedRecordsOnlyOrDeniedAsync(conn, ctx);
            }
}

    private static async Task<ActualsAuthorization> OwnedRecordsOnlyOrDeniedAsync(System.Data.IDbConnection conn, ToolContext ctx)
    {
        var ownsAnything = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Actuals WHERE CompanyId = @CompanyId AND OwnerUserId = @UserId",
            new { ctx.CompanyId, ctx.UserId }) > 0;

        if (!ownsAnything) return ActualsAuthorization.Denied;

        // Empty CostCenterIds + OwnerOverrideUserId set + RestrictToOwnedOnly=false ->
        // BuildFilter collapses the (empty) scope clause to "1=0", leaving just the ownership
        // filter in effect (see BuildFilter's BuildInClause).
        return new ActualsAuthorization(true, ActualsFilterMode.CostCenter, Array.Empty<int>(), Array.Empty<string>(),
            OwnerOverrideUserId: ctx.UserId);
    }

    /// <summary>
    /// Builds the Actuals WHERE-clause fragment (and matching params) for an authorized result.
    /// Always includes CompanyId so even a CostCenterId mix-up can't cross company boundaries.
    /// </summary>
    public static (string WhereSql, DynamicParameters Parameters) BuildFilter(ActualsAuthorization auth, int companyId)
    {
        var p = new DynamicParameters();
        p.Add("CompanyId", companyId);

        var baseSql = auth.Mode == ActualsFilterMode.ServiceCode
            ? BuildInClause(p, "Codes", auth.ServiceCodes, "ServiceCode")
            : BuildInClause(p, "CcIds", auth.CostCenterIds, "CostCenterId");

        if (auth.OwnerOverrideUserId.HasValue)
        {
            p.Add("OwnerUserId", auth.OwnerOverrideUserId.Value);
            baseSql = auth.RestrictToOwnedOnly
                ? $"({baseSql} AND OwnerUserId = @OwnerUserId)"
                : $"({baseSql} OR OwnerUserId = @OwnerUserId)";
        }

        return ($"CompanyId = @CompanyId AND {baseSql}", p);
    }

    /// <summary>
    /// "1=0" when the scope list is empty keeps the SQL valid (Dapper's "IN @x" fails on an
    /// empty collection) and correctly contributes nothing when OR'd with the owner override.
    /// </summary>
    private static string BuildInClause<T>(DynamicParameters p, string paramName, IReadOnlyCollection<T> values, string column)
    {
        if (values.Count == 0) return "1=0";
        p.Add(paramName, values);
        return $"{column} IN @{paramName}";
    }

    private static async Task<int?> ResolveCostCenterIdAsync(System.Data.IDbConnection conn, int companyId, string costCenterArg)
    {
        return await conn.QuerySingleOrDefaultAsync<int?>(
            @"SELECT CostCenterId FROM CostCenters
              WHERE CompanyId = @companyId
                AND (LOWER(CostCenterNumber) = LOWER(@arg) OR LOWER(CostCenterName) = LOWER(@arg))",
            new { companyId, arg = costCenterArg.Trim() });
    }
}
}
