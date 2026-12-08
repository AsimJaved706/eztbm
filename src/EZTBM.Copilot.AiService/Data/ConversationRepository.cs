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

public class ConversationRow
{
    public Guid ConversationId { get; }
    public int UserId { get; }
    public int CompanyId { get; }
    public string Title { get; }
    public DateTime CreatedAt { get; }
    public DateTime UpdatedAt { get; }

    public ConversationRow(Guid ConversationId, int UserId, int CompanyId, string Title, DateTime CreatedAt, DateTime UpdatedAt)
    {
        this.ConversationId = ConversationId;
        this.UserId = UserId;
        this.CompanyId = CompanyId;
        this.Title = Title;
        this.CreatedAt = CreatedAt;
        this.UpdatedAt = UpdatedAt;
    }
}

/// <summary>Dapper-based CRUD for the Conversations table.</summary>
public class ConversationRepository
{
    private readonly IDbConnectionFactory _factory;

    public ConversationRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<Guid> CreateAsync(int userId, int companyId, string title, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        return await conn.ExecuteScalarAsync<Guid>(
            "INSERT INTO Conversations (UserId, CompanyId, Title) OUTPUT INSERTED.ConversationId VALUES (@userId, @companyId, @title)",
            new { userId, companyId, title });
            }
}

    public async Task<ConversationRow> GetAsync(Guid conversationId, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        return await conn.QuerySingleOrDefaultAsync<ConversationRow>(
            @"SELECT ConversationId, UserId, CompanyId, Title, CreatedAt, UpdatedAt
              FROM Conversations WHERE ConversationId = @conversationId",
            new { conversationId });
            }
}

    public async Task<IReadOnlyList<ConversationRow>> ListByUserAsync(int userId, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        var rows = await conn.QueryAsync<ConversationRow>(
            @"SELECT ConversationId, UserId, CompanyId, Title, CreatedAt, UpdatedAt
              FROM Conversations WHERE UserId = @userId ORDER BY UpdatedAt DESC",
            new { userId });
        return rows.ToList();
            }
}

    public async Task TouchAsync(Guid conversationId, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        await conn.ExecuteAsync(
            "UPDATE Conversations SET UpdatedAt = SYSUTCDATETIME() WHERE ConversationId = @conversationId",
            new { conversationId });
            }
}
}
}
