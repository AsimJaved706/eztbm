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

using System.Data;
using Dapper;
using System.Data.SqlClient;

namespace EZTBM.Copilot.AiService.Data
{

public class AdminUserRow
{
    public int UserId { get; }
    public string Name { get; }
    public bool IsActive { get; }
    public string[] Roles { get; }
    public int[] CostCenterIds { get; }
    public int[] ServiceIds { get; }
    public int[] BusinessUnitIds { get; }

    public AdminUserRow(int UserId, string Name, bool IsActive, string[] Roles, int[] CostCenterIds, int[] ServiceIds, int[] BusinessUnitIds)
    {
        this.UserId = UserId;
        this.Name = Name;
        this.IsActive = IsActive;
        this.Roles = Roles;
        this.CostCenterIds = CostCenterIds;
        this.ServiceIds = ServiceIds;
        this.BusinessUnitIds = BusinessUnitIds;
    }
}

public class CostCenterOptionRow
{
    public int CostCenterId { get; }
    public string CostCenterNumber { get; }
    public string CostCenterName { get; }

    public CostCenterOptionRow(int CostCenterId, string CostCenterNumber, string CostCenterName)
    {
        this.CostCenterId = CostCenterId;
        this.CostCenterNumber = CostCenterNumber;
        this.CostCenterName = CostCenterName;
    }
}

public class ServiceOptionRow
{
    public int ServiceId { get; }
    public string ServiceCode { get; }
    public string ServiceName { get; }
    public int FiscalYear { get; }

    public ServiceOptionRow(int ServiceId, string ServiceCode, string ServiceName, int FiscalYear)
    {
        this.ServiceId = ServiceId;
        this.ServiceCode = ServiceCode;
        this.ServiceName = ServiceName;
        this.FiscalYear = FiscalYear;
    }
}

public class BusinessUnitOptionRow
{
    public int BusinessUnitId { get; }
    public string BuNumber { get; }
    public string BuName { get; }

    public BusinessUnitOptionRow(int BusinessUnitId, string BuNumber, string BuName)
    {
        this.BusinessUnitId = BusinessUnitId;
        this.BuNumber = BuNumber;
        this.BuName = BuName;
    }
}

public class ReferenceData
{
    public IReadOnlyList<CostCenterOptionRow> CostCenters { get; }
    public IReadOnlyList<ServiceOptionRow> Services { get; }
    public IReadOnlyList<BusinessUnitOptionRow> BusinessUnits { get; }

    public ReferenceData(IReadOnlyList<CostCenterOptionRow> CostCenters, IReadOnlyList<ServiceOptionRow> Services, IReadOnlyList<BusinessUnitOptionRow> BusinessUnits)
    {
        this.CostCenters = CostCenters;
        this.Services = Services;
        this.BusinessUnits = BusinessUnits;
    }
}

/// <summary>Result of a create/update attempt that can fail on the UQ_Users (CompanyId, Name) constraint.</summary>
public class SaveUserResult
{
    public bool Success { get; }
    public int? UserId { get; }
    public string Error { get; }

    public SaveUserResult(bool Success, int? UserId, string Error)
    {
        this.Success = Success;
        this.UserId = UserId;
        this.Error = Error;
    }
    public static SaveUserResult Ok(int userId) => new SaveUserResult(true, userId, null);
    public static SaveUserResult Fail(string error) => new SaveUserResult(false, null, error);
}

/// <summary>
/// Backs the Users admin screen (CIO/TBM Admin only, enforced by UserAdminController — this
/// class trusts whatever companyId/ids it is given, same convention as LookupRepository).
/// Follows LookupRepository's exact shape: concrete class, constructor-injected
/// IDbConnectionFactory, raw Dapper SQL.
/// </summary>
public class UserAdminRepository
{
    private readonly IDbConnectionFactory _factory;

    public UserAdminRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<AdminUserRow>> GetUsersAsync(int companyId, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {

        var users = (await conn.QueryAsync<(int UserId, string Name, bool IsActive)>(
            "SELECT UserId, Name, IsActive FROM Users WHERE CompanyId = @companyId ORDER BY Name",
            new { companyId })).ToList();

        var result = new List<AdminUserRow>(users.Count);
        foreach (var u in users)
        {
            var roles = (await conn.QueryAsync<string>(
                "SELECT Role FROM UserRoles WHERE UserId = @userId", new { userId = u.UserId })).ToArray();
            var costCenterIds = (await conn.QueryAsync<int>(
                "SELECT CostCenterId FROM UserCostCenterScope WHERE UserId = @userId", new { userId = u.UserId })).ToArray();
            var serviceIds = (await conn.QueryAsync<int>(
                "SELECT ServiceId FROM UserServiceScope WHERE UserId = @userId", new { userId = u.UserId })).ToArray();
            var businessUnitIds = (await conn.QueryAsync<int>(
                "SELECT BusinessUnitId FROM UserBusinessUnitScope WHERE UserId = @userId", new { userId = u.UserId })).ToArray();

            result.Add(new AdminUserRow(u.UserId, u.Name, u.IsActive, roles, costCenterIds, serviceIds, businessUnitIds));
        }

        return result;
            }
}

    public async Task<ReferenceData> GetReferenceDataAsync(int companyId, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {

        var costCenters = (await conn.QueryAsync<CostCenterOptionRow>(
            "SELECT CostCenterId, CostCenterNumber, CostCenterName FROM CostCenters WHERE CompanyId = @companyId ORDER BY CostCenterName",
            new { companyId })).ToList();

        // One row per ServiceCatalog entry (including FiscalYear) -- scope is assigned per
        // ServiceId today, the same grain DataImport already uses, not deduped by ServiceCode.
        var services = (await conn.QueryAsync<ServiceOptionRow>(
            "SELECT ServiceId, ServiceCode, ServiceName, FiscalYear FROM ServiceCatalog WHERE CompanyId = @companyId ORDER BY ServiceName, FiscalYear",
            new { companyId })).ToList();

        var businessUnits = (await conn.QueryAsync<BusinessUnitOptionRow>(
            "SELECT BusinessUnitId, BuNumber, BuName FROM BusinessUnits WHERE CompanyId = @companyId ORDER BY BuName",
            new { companyId })).ToList();

        return new ReferenceData(costCenters, services, businessUnits);
            }
}

    public async Task<int?> GetUserCompanyIdAsync(int userId, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        var companyId = await conn.QuerySingleOrDefaultAsync<int?>(
            "SELECT CompanyId FROM Users WHERE UserId = @userId", new { userId });
        return companyId;
            }
}

    public async Task<SaveUserResult> CreateUserAsync(
        int companyId, string name, string[] roles, int[] costCenterIds, int[] serviceIds, int[] businessUnitIds,
        CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        conn.Open();
        using (var tx = conn.BeginTransaction())
        {

        try
        {
            var userId = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO Users (CompanyId, Name, IsActive) OUTPUT INSERTED.UserId VALUES (@companyId, @name, 1)",
                new { companyId, name }, tx);

            await InsertRolesAsync(conn, tx, userId, roles);
            await InsertScopeAsync(conn, tx, userId, companyId, costCenterIds, serviceIds, businessUnitIds);

            tx.Commit();
            return SaveUserResult.Ok(userId);
        }
        catch (SqlException ex) when (IsUniqueViolation(ex))
        {
            tx.Rollback();
            return SaveUserResult.Fail("A user with this name already exists in this company.");
        }
                    }
}
}

    public async Task<SaveUserResult> UpdateUserAsync(
        int userId, string name, string[] roles, int[] costCenterIds, int[] serviceIds, int[] businessUnitIds,
        CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        conn.Open();
        using (var tx = conn.BeginTransaction())
        {

        try
        {
            var companyId = await conn.QuerySingleAsync<int>(
                "SELECT CompanyId FROM Users WHERE UserId = @userId", new { userId }, tx);

            await conn.ExecuteAsync("UPDATE Users SET Name = @name WHERE UserId = @userId", new { name, userId }, tx);

            // Full-replace is simplest and correct for a PoC form -- no need to diff.
            await conn.ExecuteAsync("DELETE FROM UserRoles WHERE UserId = @userId", new { userId }, tx);
            await conn.ExecuteAsync("DELETE FROM UserCostCenterScope WHERE UserId = @userId", new { userId }, tx);
            await conn.ExecuteAsync("DELETE FROM UserServiceScope WHERE UserId = @userId", new { userId }, tx);
            await conn.ExecuteAsync("DELETE FROM UserBusinessUnitScope WHERE UserId = @userId", new { userId }, tx);

            await InsertRolesAsync(conn, tx, userId, roles);
            await InsertScopeAsync(conn, tx, userId, companyId, costCenterIds, serviceIds, businessUnitIds);

            tx.Commit();
            return SaveUserResult.Ok(userId);
        }
        catch (SqlException ex) when (IsUniqueViolation(ex))
        {
            tx.Rollback();
            return SaveUserResult.Fail("A user with this name already exists in this company.");
        }
                    }
}
}

    public async Task SetActiveAsync(int userId, bool isActive, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        await conn.ExecuteAsync("UPDATE Users SET IsActive = @isActive WHERE UserId = @userId", new { isActive, userId });
            }
}

    private static async Task InsertRolesAsync(IDbConnection conn, IDbTransaction tx, int userId, string[] roles)
    {
        foreach (var role in roles)
        {
            await conn.ExecuteAsync(
                "INSERT INTO UserRoles (UserId, Role) VALUES (@userId, @role)", new { userId, role }, tx);
        }
    }

    /// <summary>
    /// Inserts scope rows validated against companyId so a tampered id can never attach scope
    /// from another company -- the WHERE clause silently drops any id that doesn't belong to
    /// companyId rather than erroring.
    /// </summary>
    private static async Task InsertScopeAsync(
        IDbConnection conn, IDbTransaction tx, int userId, int companyId,
        int[] costCenterIds, int[] serviceIds, int[] businessUnitIds)
    {
        if (costCenterIds.Length > 0)
        {
            await conn.ExecuteAsync(
                @"INSERT INTO UserCostCenterScope (UserId, CostCenterId)
                  SELECT @userId, CostCenterId FROM CostCenters WHERE CostCenterId = @id AND CompanyId = @companyId",
                costCenterIds.Select(id => new { userId, id, companyId }), tx);
        }

        if (serviceIds.Length > 0)
        {
            await conn.ExecuteAsync(
                @"INSERT INTO UserServiceScope (UserId, ServiceId)
                  SELECT @userId, ServiceId FROM ServiceCatalog WHERE ServiceId = @id AND CompanyId = @companyId",
                serviceIds.Select(id => new { userId, id, companyId }), tx);
        }

        if (businessUnitIds.Length > 0)
        {
            await conn.ExecuteAsync(
                @"INSERT INTO UserBusinessUnitScope (UserId, BusinessUnitId)
                  SELECT @userId, BusinessUnitId FROM BusinessUnits WHERE BusinessUnitId = @id AND CompanyId = @companyId",
                businessUnitIds.Select(id => new { userId, id, companyId }), tx);
        }
    }

    private static bool IsUniqueViolation(SqlException ex) => ex.Number == 2627 || ex.Number == 2601;
}
}
