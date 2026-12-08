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

public class UsageSummaryRow
{
    public int AiCalls { get; }
    public long TotalTokens { get; }
    public decimal TotalCostUsd { get; }

    public UsageSummaryRow(int AiCalls, long TotalTokens, decimal TotalCostUsd)
    {
        this.AiCalls = AiCalls;
        this.TotalTokens = TotalTokens;
        this.TotalCostUsd = TotalCostUsd;
    }
}

public class UsageByUserRow
{
    public int UserId { get; }
    public string UserName { get; }
    public int AiCalls { get; }
    public long TotalTokens { get; }
    public decimal TotalCostUsd { get; }

    public UsageByUserRow(int UserId, string UserName, int AiCalls, long TotalTokens, decimal TotalCostUsd)
    {
        this.UserId = UserId;
        this.UserName = UserName;
        this.AiCalls = AiCalls;
        this.TotalTokens = TotalTokens;
        this.TotalCostUsd = TotalCostUsd;
    }
}

public class UsageByDayRow
{
    public DateTime Day { get; }
    public int AiCalls { get; }
    public long TotalTokens { get; }
    public decimal TotalCostUsd { get; }

    public UsageByDayRow(DateTime Day, int AiCalls, long TotalTokens, decimal TotalCostUsd)
    {
        this.Day = Day;
        this.AiCalls = AiCalls;
        this.TotalTokens = TotalTokens;
        this.TotalCostUsd = TotalCostUsd;
    }
}

public class UsageReport
{
    public UsageSummaryRow Summary { get; }
    public IReadOnlyList<UsageByUserRow> ByUser { get; }
    public IReadOnlyList<UsageByDayRow> ByDay { get; }

    public UsageReport(UsageSummaryRow Summary, IReadOnlyList<UsageByUserRow> ByUser, IReadOnlyList<UsageByDayRow> ByDay)
    {
        this.Summary = Summary;
        this.ByUser = ByUser;
        this.ByDay = ByDay;
    }
}

/// <summary>
/// Backs the company-wide Usage dashboard (plan section 2 of the Settings/Usage plan).
/// Same convention as LookupRepository/UserAdminRepository: concrete class,
/// constructor-injected IDbConnectionFactory, raw Dapper SQL -- trusts whatever companyId/sinceUtc
/// it is given (the controller enforces the CIO/TBM Admin + company-match gate).
///
/// Only AiRequestLog rows with StepName='LlmCall' AND Status='Success' count as one AI call each
/// -- a request's other step rows (Receive/ToolCall/etc) must never be double-counted.
/// </summary>
public class UsageRepository
{
    private readonly IDbConnectionFactory _factory;

    public UsageRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<UsageReport> GetUsageAsync(int companyId, DateTime sinceUtc, DateTime? untilUtc = null, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {

        var summary = await conn.QuerySingleAsync<UsageSummaryRow>(
            @"SELECT
                COUNT(*) AS AiCalls,
                CAST(ISNULL(SUM(ISNULL(InputTokens, 0) + ISNULL(CachedReadTokens, 0) + ISNULL(OutputTokens, 0)), 0) AS BIGINT) AS TotalTokens,
                ISNULL(SUM(CostUsd), 0) AS TotalCostUsd
              FROM AiRequestLog
              WHERE CompanyId = @companyId AND StepName = 'LlmCall' AND Status = 'Success' AND Timestamp >= @sinceUtc
                AND (@untilUtc IS NULL OR Timestamp < @untilUtc)",
            new { companyId, sinceUtc, untilUtc });

        var byUser = (await conn.QueryAsync<UsageByUserRow>(
            @"SELECT u.UserId, u.Name AS UserName,
                     COUNT(*) AS AiCalls,
                     CAST(ISNULL(SUM(ISNULL(l.InputTokens, 0) + ISNULL(l.CachedReadTokens, 0) + ISNULL(l.OutputTokens, 0)), 0) AS BIGINT) AS TotalTokens,
                     ISNULL(SUM(l.CostUsd), 0) AS TotalCostUsd
              FROM AiRequestLog l
              JOIN Users u ON u.UserId = l.UserId
              WHERE l.CompanyId = @companyId AND l.StepName = 'LlmCall' AND l.Status = 'Success' AND l.Timestamp >= @sinceUtc
                AND (@untilUtc IS NULL OR l.Timestamp < @untilUtc)
              GROUP BY u.UserId, u.Name
              ORDER BY TotalCostUsd DESC",
            new { companyId, sinceUtc, untilUtc })).ToList();

        var byDay = (await conn.QueryAsync<UsageByDayRow>(
            @"SELECT CAST(Timestamp AS DATE) AS Day,
                     COUNT(*) AS AiCalls,
                     CAST(ISNULL(SUM(ISNULL(InputTokens, 0) + ISNULL(CachedReadTokens, 0) + ISNULL(OutputTokens, 0)), 0) AS BIGINT) AS TotalTokens,
                     ISNULL(SUM(CostUsd), 0) AS TotalCostUsd
              FROM AiRequestLog
              WHERE CompanyId = @companyId AND StepName = 'LlmCall' AND Status = 'Success' AND Timestamp >= @sinceUtc
                AND (@untilUtc IS NULL OR Timestamp < @untilUtc)
              GROUP BY CAST(Timestamp AS DATE)
              ORDER BY Day ASC",
            new { companyId, sinceUtc, untilUtc })).ToList();

        return new UsageReport(summary, byUser, byDay);
            }
}
}
}
