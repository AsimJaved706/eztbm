using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using EZTBM.Copilot.AiService.Data;

namespace EZTBM.Copilot.AiService.Tools
{

/// <summary>
/// Authorization decision for a Budget-querying tool. Deliberately a near-duplicate of
/// ActualsAuthorizationResolver/ActualsAuthorization rather than a shared abstraction -- the
/// client has explicitly said duplicate code is fine in service of covering more use cases, and
/// Budget's shape differs just enough (no ServiceCode column at all, so there's no Service-Owner
/// scoping path) that forcing a shared base class would cost more than it saves.
///
/// Same record-level OwnerUserId override semantics as Actuals: a user sees a Budget row if they
/// own its cost center OR if they are personally the row's owner, even without cost-center access.
/// </summary>
public class BudgetAuthorization
{
    public bool Authorized { get; }
    public IReadOnlyList<int> CostCenterIds { get; }
    public int? OwnerOverrideUserId { get; }
    public bool RestrictToOwnedOnly { get; }

    public BudgetAuthorization(bool Authorized, IReadOnlyList<int> CostCenterIds, int? OwnerOverrideUserId = null, bool RestrictToOwnedOnly = false)
    {
        this.Authorized = Authorized;
        this.CostCenterIds = CostCenterIds;
        this.OwnerOverrideUserId = OwnerOverrideUserId;
        this.RestrictToOwnedOnly = RestrictToOwnedOnly;
    }

    public static readonly BudgetAuthorization Denied = new BudgetAuthorization(false, Array.Empty<int>());
}

/// <summary>
/// Shared logic for Budget-querying tools. Resolves an optional "cost_center" argument plus the
/// caller's role-based scope into an authorized filter, or denies. Budget has no ServiceCode
/// column, so Service-Owner-only callers have no scope-based access here -- they fall straight to
/// the owned-records-only check, same as a Business Unit Owner.
/// </summary>
public class BudgetAuthorizationResolver
{
    private readonly IDbConnectionFactory _factory;

    public BudgetAuthorizationResolver(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<BudgetAuthorization> ResolveAsync(ToolContext ctx, string costCenterArg, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
            bool hasFullCompanyAccess = ctx.Roles.Any(r => r == "CIO" || r == "TBM Admin");

            if (!string.IsNullOrWhiteSpace(costCenterArg))
            {
                var ccId = await ResolveCostCenterIdAsync(conn, ctx.CompanyId, costCenterArg);
                if (ccId is null) return BudgetAuthorization.Denied;

                if (hasFullCompanyAccess || ctx.ScopedCostCenterIds.Contains(ccId.Value))
                    return new BudgetAuthorization(true, new[] { ccId.Value });

                var ownsAnyHere = await conn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM Budget WHERE CompanyId = @CompanyId AND CostCenterId = @CcId AND OwnerUserId = @UserId",
                    new { ctx.CompanyId, CcId = ccId.Value, ctx.UserId }) > 0;

                if (!ownsAnyHere) return BudgetAuthorization.Denied;

                return new BudgetAuthorization(true, new[] { ccId.Value },
                    OwnerOverrideUserId: ctx.UserId, RestrictToOwnedOnly: true);
            }

            if (hasFullCompanyAccess)
            {
                var allIds = (await conn.QueryAsync<int>(
                    "SELECT CostCenterId FROM CostCenters WHERE CompanyId = @CompanyId",
                    new { ctx.CompanyId })).ToList();
                return new BudgetAuthorization(true, allIds);
            }

            if (ctx.ScopedCostCenterIds.Count > 0)
                return new BudgetAuthorization(true, ctx.ScopedCostCenterIds.ToList(), OwnerOverrideUserId: ctx.UserId);

            return await OwnedRecordsOnlyOrDeniedAsync(conn, ctx);
        }
    }

    private static async Task<BudgetAuthorization> OwnedRecordsOnlyOrDeniedAsync(System.Data.IDbConnection conn, ToolContext ctx)
    {
        var ownsAnything = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Budget WHERE CompanyId = @CompanyId AND OwnerUserId = @UserId",
            new { ctx.CompanyId, ctx.UserId }) > 0;

        if (!ownsAnything) return BudgetAuthorization.Denied;

        return new BudgetAuthorization(true, Array.Empty<int>(), OwnerOverrideUserId: ctx.UserId);
    }

    public static (string WhereSql, DynamicParameters Parameters) BuildFilter(BudgetAuthorization auth, int companyId)
    {
        var p = new DynamicParameters();
        p.Add("CompanyId", companyId);

        var baseSql = BuildInClause(p, "CcIds", auth.CostCenterIds, "CostCenterId");

        if (auth.OwnerOverrideUserId.HasValue)
        {
            p.Add("OwnerUserId", auth.OwnerOverrideUserId.Value);
            baseSql = auth.RestrictToOwnedOnly
                ? $"({baseSql} AND OwnerUserId = @OwnerUserId)"
                : $"({baseSql} OR OwnerUserId = @OwnerUserId)";
        }

        return ($"CompanyId = @CompanyId AND {baseSql}", p);
    }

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
