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

public class MessageRow
{
    public Guid MessageId { get; }
    public Guid ConversationId { get; }
    public Guid? RequestId { get; }
    public string Role { get; }
    public string Content { get; }
    public DateTime CreatedAt { get; }

    public MessageRow(Guid MessageId, Guid ConversationId, Guid? RequestId, string Role, string Content, DateTime CreatedAt)
    {
        this.MessageId = MessageId;
        this.ConversationId = ConversationId;
        this.RequestId = RequestId;
        this.Role = Role;
        this.Content = Content;
        this.CreatedAt = CreatedAt;
    }
}

/// <summary>Dapper-based CRUD for the Messages table.</summary>
public class MessageRepository
{
    private readonly IDbConnectionFactory _factory;

    public MessageRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task InsertAsync(Guid conversationId, Guid? requestId, string role, string content, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        await conn.ExecuteAsync(
            "INSERT INTO Messages (ConversationId, RequestId, Role, Content) VALUES (@conversationId, @requestId, @role, @content)",
            new { conversationId, requestId, role, content });
            }
}

    public async Task<IReadOnlyList<MessageRow>> GetAllAsync(Guid conversationId, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        var rows = await conn.QueryAsync<MessageRow>(
            @"SELECT MessageId, ConversationId, RequestId, Role, Content, CreatedAt
              FROM Messages WHERE ConversationId = @conversationId ORDER BY CreatedAt ASC",
            new { conversationId });
        return rows.ToList();
            }
}

    /// <summary>
    /// Brief 5.1 step 2: the last <paramref name="turns"/> turns (2*turns messages) verbatim,
    /// oldest first. If older messages exist beyond that window, Truncated is true so the
    /// caller can prepend the "[earlier conversation not shown]" marker — no summarization call
    /// in Iteration 1.
    /// </summary>
    public async Task<(IReadOnlyList<(string Role, string Content)> History, bool Truncated)> GetLastTurnsAsync(
        Guid conversationId, int turns, CancellationToken ct = default)
    {
        using (var conn = _factory.Create())
        {
        var take = turns * 2;

        var totalCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Messages WHERE ConversationId = @conversationId",
            new { conversationId });

        var rows = (await conn.QueryAsync<(string Role, string Content)>(
            @"SELECT TOP (@take) Role, Content FROM Messages
              WHERE ConversationId = @conversationId
              ORDER BY CreatedAt DESC",
            new { conversationId, take })).Reverse().ToList();

        var truncated = totalCount > rows.Count;
        return (rows, truncated);
            }
}
}
}
