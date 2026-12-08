using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using EZTBM.Copilot.AiService.Data;

namespace EZTBM.Copilot.AiService.Tools
{

public enum ServiceTcoFilterMode { CostCenterNumber, ServiceId }

/// <summary>
/// Authorization decision for get_service_tco. ServiceCatalog has no CostCenterId FK (just a
/// free-text CostCenterNumber) and no OwnerUserId column -- unlike Actuals/Budget, there's no
/// record-level override here, just two distinct scope paths that can both legitimately apply:
/// a Cost Center Owner sees services mapped to their cost center(s); a Service Owner (with no
/// cost-center scope at all) sees the services they personally own, regardless of cost center.
/// </summary>
public class ServiceTcoAuthorization
{
    public bool Authorized { get; }
    public ServiceTcoFilterMode Mode { get; }
    public IReadOnlyList<string> CostCenterNumbers { get; }
    public IReadOnlyList<int> ServiceIds { get; }

    public ServiceTcoAuthorization(bool Authorized, ServiceTcoFilterMode Mode, IReadOnlyList<string> CostCenterNumbers, IReadOnlyList<int> ServiceIds)
    {
        this.Authorized = Authorized;
        this.Mode = Mode;
        this.CostCenterNumbers = CostCenterNumbers;
        this.ServiceIds = ServiceIds;
    }

    public static readonly ServiceTcoAuthorization Denied =
        new ServiceTcoAuthorization(false, ServiceTcoFilterMode.CostCenterNumber, Array.Empty<string>(), Array.Empty<int>());
}

/// <summary>
/// Rules:
/// - cost_center given: must resolve within ctx.CompanyId and be in ctx.ScopedCostCenterIds (or
///   caller has full-company access). Not found or out of scope -> denied, identical shape either
///   way (no existence leak).
/// - cost_center omitted: Cost-Center-Owner-shaped callers (ScopedCostCenterIds non-empty) get
///   all their cost centers' mapped services. Full-company roles get every cost center in the
///   company. Otherwise, a caller with ScopedServiceIds (Service Owner) gets their own owned
///   services directly, by ServiceId, regardless of cost center. Zero scope of either kind ->
///   denied.
/// - A resolved, in-scope cost center with zero mapped services is NOT a denial -- it's a real,
///   authorized empty result (same "zero is a real answer" principle as Actuals/Budget).
/// </summary>
public class ServiceTcoAuthorizationResolver
{
    private readonly IDbConnectionFactory _factory;

    public ServiceTcoAuthorizationResolver(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<ServiceTcoAuthorization> ResolveAsync(ToolContext ctx, string costCenterArg, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
            bool hasFullCompanyAccess = ctx.Roles.Any(r => r == "CIO" || r == "TBM Admin");

            if (!string.IsNullOrWhiteSpace(costCenterArg))
            {
                var cc = await conn.QuerySingleOrDefaultAsync<(int CostCenterId, string CostCenterNumber)?>(
                    @"SELECT CostCenterId, CostCenterNumber FROM CostCenters
                      WHERE CompanyId = @companyId
                        AND (LOWER(CostCenterNumber) = LOWER(@arg) OR LOWER(CostCenterName) = LOWER(@arg))",
                    new { companyId = ctx.CompanyId, arg = costCenterArg.Trim() });

                if (cc is null) return ServiceTcoAuthorization.Denied;

                if (!hasFullCompanyAccess && !ctx.ScopedCostCenterIds.Contains(cc.Value.CostCenterId))
                    return ServiceTcoAuthorization.Denied;

                return new ServiceTcoAuthorization(true, ServiceTcoFilterMode.CostCenterNumber, new[] { cc.Value.CostCenterNumber }, Array.Empty<int>());
            }

            if (hasFullCompanyAccess)
            {
                var allNumbers = (await conn.QueryAsync<string>(
                    "SELECT CostCenterNumber FROM CostCenters WHERE CompanyId = @companyId",
                    new { companyId = ctx.CompanyId })).ToList();
                return new ServiceTcoAuthorization(true, ServiceTcoFilterMode.CostCenterNumber, allNumbers, Array.Empty<int>());
            }

            if (ctx.ScopedCostCenterIds.Count > 0)
            {
                var numbers = (await conn.QueryAsync<string>(
                    "SELECT CostCenterNumber FROM CostCenters WHERE CompanyId = @companyId AND CostCenterId IN @ids",
                    new { companyId = ctx.CompanyId, ids = ctx.ScopedCostCenterIds })).ToList();
                return new ServiceTcoAuthorization(true, ServiceTcoFilterMode.CostCenterNumber, numbers, Array.Empty<int>());
            }

            if (ctx.ScopedServiceIds.Count > 0)
                return new ServiceTcoAuthorization(true, ServiceTcoFilterMode.ServiceId, Array.Empty<string>(), ctx.ScopedServiceIds.ToList());

            return ServiceTcoAuthorization.Denied;
        }
    }

    public static (string WhereSql, DynamicParameters Parameters) BuildFilter(ServiceTcoAuthorization auth, int companyId)
    {
        var p = new DynamicParameters();
        p.Add("CompanyId", companyId);

        string baseSql;
        if (auth.Mode == ServiceTcoFilterMode.ServiceId)
        {
            if (auth.ServiceIds.Count == 0) { baseSql = "1=0"; }
            else { p.Add("Ids", auth.ServiceIds); baseSql = "ServiceId IN @Ids"; }
        }
        else
        {
            if (auth.CostCenterNumbers.Count == 0) { baseSql = "1=0"; }
            else { p.Add("Numbers", auth.CostCenterNumbers); baseSql = "CostCenterNumber IN @Numbers"; }
        }

        return ($"CompanyId = @CompanyId AND {baseSql}", p);
    }
}
}
