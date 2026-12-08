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

namespace EZTBM.Copilot.AiService.Access
{

/// <summary>
/// Loads a user's company, roles and scope straight from the database by UserId.
/// This is the ONLY place a UserScope gets constructed; it never trusts anything
/// from the request body other than the UserId itself.
/// </summary>
public class UserScopeLoader
{
    private readonly IDbConnectionFactory _factory;

    public UserScopeLoader(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    /// <summary>
    /// Loads the scope for <paramref name="userId"/>.
    /// Throws <see cref="InvalidOperationException"/> if the user doesn't exist — callers
    /// (the orchestrator) are expected to have validated the UserId already (e.g. at login),
    /// so a missing user here is treated as a programming/data error rather than a normal
    /// "not found" the caller should branch on.
    /// </summary>
    public async Task<UserScope> LoadAsync(int userId)
    {
        using (var conn = _factory.Create())
        {

        var user = await conn.QuerySingleOrDefaultAsync<(int UserId, string UserName, int CompanyId, string CompanyName)>(
            @"SELECT u.UserId, u.Name AS UserName, u.CompanyId, c.Name AS CompanyName
              FROM Users u
              JOIN Companies c ON c.CompanyId = u.CompanyId
              WHERE u.UserId = @userId",
            new { userId });

        if (user.UserId == 0 && user.UserName is null)
            throw new InvalidOperationException($"User {userId} not found.");

        var roles = (await conn.QueryAsync<string>(
            "SELECT Role FROM UserRoles WHERE UserId = @userId",
            new { userId })).ToArray();

        var costCenterIds = (await conn.QueryAsync<int>(
            "SELECT CostCenterId FROM UserCostCenterScope WHERE UserId = @userId",
            new { userId })).ToArray();

        var serviceIds = (await conn.QueryAsync<int>(
            "SELECT ServiceId FROM UserServiceScope WHERE UserId = @userId",
            new { userId })).ToArray();

        var businessUnitIds = (await conn.QueryAsync<int>(
            "SELECT BusinessUnitId FROM UserBusinessUnitScope WHERE UserId = @userId",
            new { userId })).ToArray();

        return new UserScope(
            user.UserId,
            user.UserName,
            user.CompanyId,
            user.CompanyName,
            roles,
            costCenterIds,
            serviceIds,
            businessUnitIds);
            }
}
}
}
