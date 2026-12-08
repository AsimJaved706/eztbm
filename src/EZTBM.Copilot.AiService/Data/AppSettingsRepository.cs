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

public class AppSettingRow
{
    public string Key { get; }
    public string Value { get; }
    public bool IsEncrypted { get; }
    public DateTime UpdatedAt { get; }
    public int? UpdatedByUserId { get; }

    public AppSettingRow(string Key, string Value, bool IsEncrypted, DateTime UpdatedAt, int? UpdatedByUserId)
    {
        this.Key = Key;
        this.Value = Value;
        this.IsEncrypted = IsEncrypted;
        this.UpdatedAt = UpdatedAt;
        this.UpdatedByUserId = UpdatedByUserId;
    }
}

/// <summary>
/// Backs the generic AppSettings key-value table (plan section 1 of the Settings/Usage plan).
/// Same convention as LookupRepository: concrete class, constructor-injected
/// IDbConnectionFactory, raw Dapper SQL. Wrapped by Config/AiSettingsProvider, which owns the
/// Protect/Unprotect and config-fallback logic -- this class is a plain get/set over the table.
/// </summary>
public class AppSettingsRepository
{
    private readonly IDbConnectionFactory _factory;

    public AppSettingsRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<AppSettingRow> GetAsync(string key, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        return await conn.QuerySingleOrDefaultAsync<AppSettingRow>(
            "SELECT [Key], Value, IsEncrypted, UpdatedAt, UpdatedByUserId FROM AppSettings WHERE [Key] = @key",
            new { key });
            }
}

    /// <summary>Upsert: UPDATE first, INSERT only if no row was affected -- avoids a second round-trip for the common "already exists" case once a setting has been written once.</summary>
    public async Task SetAsync(string key, string value, bool isEncrypted, int updatedByUserId, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {

        var updated = await conn.ExecuteAsync(
            @"UPDATE AppSettings
              SET Value = @value, IsEncrypted = @isEncrypted, UpdatedAt = SYSUTCDATETIME(), UpdatedByUserId = @updatedByUserId
              WHERE [Key] = @key",
            new { key, value, isEncrypted, updatedByUserId });

        if (updated == 0)
        {
            await conn.ExecuteAsync(
                @"INSERT INTO AppSettings ([Key], Value, IsEncrypted, UpdatedAt, UpdatedByUserId)
                  VALUES (@key, @value, @isEncrypted, SYSUTCDATETIME(), @updatedByUserId)",
                new { key, value, isEncrypted, updatedByUserId });
        }
            }
}
}
}
