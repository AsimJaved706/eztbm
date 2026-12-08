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

namespace EZTBM.Copilot.AiService.Data
{

public class CompanyRow
{
    public int CompanyId { get; }
    public string Code { get; }
    public string Name { get; }
    public string Kind { get; }

    public CompanyRow(int CompanyId, string Code, string Name, string Kind)
    {
        this.CompanyId = CompanyId;
        this.Code = Code;
        this.Name = Name;
        this.Kind = Kind;
    }
}
public class UserRow
{
    public int UserId { get; }
    public int CompanyId { get; }
    public string Name { get; }
    public string RoleLabel { get; }

    public UserRow(int UserId, int CompanyId, string Name, string RoleLabel)
    {
        this.UserId = UserId;
        this.CompanyId = CompanyId;
        this.Name = Name;
        this.RoleLabel = RoleLabel;
    }
}

/// <summary>Read-only lookups backing the login dropdowns (brief 4.1 / 4.4).</summary>
public class LookupRepository
{
    private readonly IDbConnectionFactory _factory;

    public LookupRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<CompanyRow>> GetCompaniesAsync(CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        var rows = await conn.QueryAsync<CompanyRow>(
            "SELECT CompanyId, Code, Name, Kind FROM Companies ORDER BY Name");
        return rows.ToList();
            }
}

    public async Task<IReadOnlyList<UserRow>> GetUsersAsync(int companyId, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        var rows = await conn.QueryAsync<UserRow>(
            @"SELECT u.UserId, u.CompanyId, u.Name,
                     STRING_AGG(r.Role, ', ') AS RoleLabel
              FROM Users u
              LEFT JOIN UserRoles r ON r.UserId = u.UserId
              WHERE u.CompanyId = @companyId AND u.IsActive = 1
              GROUP BY u.UserId, u.CompanyId, u.Name
              ORDER BY u.Name",
            new { companyId });
        return rows.ToList();
            }
}

    public async Task<IReadOnlyList<string>> GetCostCenterNamesAsync(IReadOnlyList<int> costCenterIds, CancellationToken ct = default)
    {
        if (costCenterIds.Count == 0) return Array.Empty<string>();

        using (var conn = _factory.Create())
        {
        var rows = await conn.QueryAsync<string>(
            "SELECT CostCenterName FROM CostCenters WHERE CostCenterId IN @ids ORDER BY CostCenterName",
            new { ids = costCenterIds });
        return rows.ToList();
            }
}
}
}
