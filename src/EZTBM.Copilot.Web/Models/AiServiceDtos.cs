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

namespace EZTBM.Copilot.Web.Models
{

// DTOs mirroring the real AiService controller/response shapes exactly (field names match the
// records in src/EZTBM.Copilot.AiService/Data/*.cs and Orchestration/ChatModels.cs — read
// before writing this file, per the phase 4 brief). AiServiceClient deserializes with
// PropertyNameCaseInsensitive=true so the camelCase JSON ASP.NET Core emits (companyId, etc.)
// binds to these PascalCase properties without needing JsonPropertyName attributes.

/// <summary>Mirrors AiService's PagedResult&lt;T&gt; -- one page of rows plus the total row count
/// across all pages, so the Log/ApiLog pages can render a real numbered pager instead of a bare
/// Prev/Next with no sense of scale.</summary>
public class PagedResultDto<T>
{
    public List<T> Rows { get; set; } = new List<T>();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public class CompanyDto
{
    public int CompanyId { get; }
    public string Code { get; }
    public string Name { get; }
    public string Kind { get; }

    public CompanyDto(int CompanyId, string Code, string Name, string Kind)
    {
        this.CompanyId = CompanyId;
        this.Code = Code;
        this.Name = Name;
        this.Kind = Kind;
    }
}

public class UserDto
{
    public int UserId { get; }
    public int CompanyId { get; }
    public string Name { get; }
    public string RoleLabel { get; }

    public UserDto(int UserId, int CompanyId, string Name, string RoleLabel)
    {
        this.UserId = UserId;
        this.CompanyId = CompanyId;
        this.Name = Name;
        this.RoleLabel = RoleLabel;
    }
}

public class ConversationDto
{
    public Guid ConversationId { get; }
    public int UserId { get; }
    public int CompanyId { get; }
    public string Title { get; }
    public DateTime CreatedAt { get; }
    public DateTime UpdatedAt { get; }

    public ConversationDto(Guid ConversationId, int UserId, int CompanyId, string Title, DateTime CreatedAt, DateTime UpdatedAt)
    {
        this.ConversationId = ConversationId;
        this.UserId = UserId;
        this.CompanyId = CompanyId;
        this.Title = Title;
        this.CreatedAt = CreatedAt;
        this.UpdatedAt = UpdatedAt;
    }
}

public class MessageDto
{
    public Guid MessageId { get; }
    public Guid ConversationId { get; }
    public Guid? RequestId { get; }
    public string Role { get; }
    public string Content { get; }
    public DateTime CreatedAt { get; }
    public int? AiCalls { get; }
    public int? InputTokens { get; }
    public int? CachedTokens { get; }
    public int? OutputTokens { get; }
    public decimal? CostUsd { get; }
    public int? DurationMs { get; }

    public MessageDto(Guid MessageId, Guid ConversationId, Guid? RequestId, string Role, string Content, DateTime CreatedAt,
        int? AiCalls, int? InputTokens, int? CachedTokens, int? OutputTokens, decimal? CostUsd, int? DurationMs)
    {
        this.MessageId = MessageId;
        this.ConversationId = ConversationId;
        this.RequestId = RequestId;
        this.Role = Role;
        this.Content = Content;
        this.CreatedAt = CreatedAt;
        this.AiCalls = AiCalls;
        this.InputTokens = InputTokens;
        this.CachedTokens = CachedTokens;
        this.OutputTokens = OutputTokens;
        this.CostUsd = CostUsd;
        this.DurationMs = DurationMs;
    }
}

/// <summary>Matches AiService's ChatResponse record exactly (brief 4.4 / plan step 8).</summary>
public class ChatResponseDto
{
    public Guid ConversationId { get; }
    public Guid RequestId { get; }
    public string Answer { get; }
    public int AiCalls { get; }
    public int InputTokens { get; }
    public int CachedTokens { get; }
    public int OutputTokens { get; }
    public decimal CostUsd { get; }
    public int DurationMs { get; }

    public ChatResponseDto(Guid ConversationId, Guid RequestId, string Answer, int AiCalls, int InputTokens, int CachedTokens, int OutputTokens, decimal CostUsd, int DurationMs)
    {
        this.ConversationId = ConversationId;
        this.RequestId = RequestId;
        this.Answer = Answer;
        this.AiCalls = AiCalls;
        this.InputTokens = InputTokens;
        this.CachedTokens = CachedTokens;
        this.OutputTokens = OutputTokens;
        this.CostUsd = CostUsd;
        this.DurationMs = DurationMs;
    }
}

/// <summary>Matches AiService's AiRequestLogRow exactly (db\003_schema_app.sql / plan section 2).</summary>
public class AiRequestLogRowDto
{
    public long LogId { get; }
    public Guid RequestId { get; }
    public Guid? ConversationId { get; }
    public int StepNo { get; }
    public string StepName { get; }
    public DateTime Timestamp { get; }
    public int? CompanyId { get; }
    public int? UserId { get; }
    public string UserRole { get; }
    public string UserQuery { get; }
    public string Input { get; }
    public string Output { get; }
    public string ToolName { get; }
    public string AuthorizationResult { get; }
    public string Model { get; }
    public int? LlmCallNo { get; }
    public string StopReason { get; }
    public int? InputTokens { get; }
    public int? CachedReadTokens { get; }
    public int? CacheWriteTokens { get; }
    public int? OutputTokens { get; }
    public decimal? CostUsd { get; }
    public int? DurationMs { get; }
    public string Status { get; }
    public string ErrorMessage { get; }

    public AiRequestLogRowDto(long LogId, Guid RequestId, Guid? ConversationId, int StepNo, string StepName, DateTime Timestamp, int? CompanyId, int? UserId, string UserRole, string UserQuery, string Input, string Output, string ToolName, string AuthorizationResult, string Model, int? LlmCallNo, string StopReason, int? InputTokens, int? CachedReadTokens, int? CacheWriteTokens, int? OutputTokens, decimal? CostUsd, int? DurationMs, string Status, string ErrorMessage)
    {
        this.LogId = LogId;
        this.RequestId = RequestId;
        this.ConversationId = ConversationId;
        this.StepNo = StepNo;
        this.StepName = StepName;
        this.Timestamp = Timestamp;
        this.CompanyId = CompanyId;
        this.UserId = UserId;
        this.UserRole = UserRole;
        this.UserQuery = UserQuery;
        this.Input = Input;
        this.Output = Output;
        this.ToolName = ToolName;
        this.AuthorizationResult = AuthorizationResult;
        this.Model = Model;
        this.LlmCallNo = LlmCallNo;
        this.StopReason = StopReason;
        this.InputTokens = InputTokens;
        this.CachedReadTokens = CachedReadTokens;
        this.CacheWriteTokens = CacheWriteTokens;
        this.OutputTokens = OutputTokens;
        this.CostUsd = CostUsd;
        this.DurationMs = DurationMs;
        this.Status = Status;
        this.ErrorMessage = ErrorMessage;
    }
}

/// <summary>Matches AiService's ApiCallLogRow exactly (db\006_api_call_log.sql).</summary>
public class ApiCallLogRowDto
{
    public long ApiCallLogId { get; }
    public Guid RequestId { get; }
    public Guid? ConversationId { get; }
    public int OperationSequenceNo { get; }
    public DateTime CreatedAtUtc { get; }
    public string QueryStage { get; }
    public string EndpointName { get; }
    public string EndpointDetail { get; }
    public string EndpointUrl { get; }
    public string EndpointProtocol { get; }
    public string AuthType { get; }
    public string AdditionalInstructionsSource { get; }
    public string RequestPayload { get; }
    public string ResponsePayload { get; }
    public int? DurationMs { get; }
    public string Status { get; }
    public string ErrorMessage { get; }

    public ApiCallLogRowDto(long ApiCallLogId, Guid RequestId, Guid? ConversationId, int OperationSequenceNo, DateTime CreatedAtUtc, string QueryStage, string EndpointName, string EndpointDetail, string EndpointUrl, string EndpointProtocol, string AuthType, string AdditionalInstructionsSource, string RequestPayload, string ResponsePayload, int? DurationMs, string Status, string ErrorMessage)
    {
        this.ApiCallLogId = ApiCallLogId;
        this.RequestId = RequestId;
        this.ConversationId = ConversationId;
        this.OperationSequenceNo = OperationSequenceNo;
        this.CreatedAtUtc = CreatedAtUtc;
        this.QueryStage = QueryStage;
        this.EndpointName = EndpointName;
        this.EndpointDetail = EndpointDetail;
        this.EndpointUrl = EndpointUrl;
        this.EndpointProtocol = EndpointProtocol;
        this.AuthType = AuthType;
        this.AdditionalInstructionsSource = AdditionalInstructionsSource;
        this.RequestPayload = RequestPayload;
        this.ResponsePayload = ResponsePayload;
        this.DurationMs = DurationMs;
        this.Status = Status;
        this.ErrorMessage = ErrorMessage;
    }
}

/// <summary>Body posted by wwwroot/js/chat.js to ChatController.Send (browser -> Web only; UserId comes from session server-side, never trusted from the client).</summary>
public class SendMessageDto
{
    public Guid? ConversationId { get; }
    public string Message { get; }

    public SendMessageDto(Guid? ConversationId, string Message)
    {
        this.ConversationId = ConversationId;
        this.Message = Message;
    }
}

/// <summary>JSON shape returned by LoginController.GetUsers for the cascading user dropdown (brief 4.1).</summary>
public class UserOptionDto
{
    public int UserId { get; }
    public string Name { get; }
    public string RoleLabel { get; }

    public UserOptionDto(int UserId, string Name, string RoleLabel)
    {
        this.UserId = UserId;
        this.Name = Name;
        this.RoleLabel = RoleLabel;
    }
}

/// <summary>Per-table inserted/updated counts, part of ImportResultDto.</summary>
public class ImportTableResultDto
{
    public int Inserted { get; set; }
    public int Updated { get; set; }
}

/// <summary>Sheet/row/message for a validation failure, part of ImportResultDto.</summary>
public class ImportErrorDto
{
    public string Sheet { get; set; }
    public int Row { get; set; }
    public string Message { get; set; }
}

/// <summary>Mirrors AiService's DataImportController response shape (api/admin/data-import).</summary>
public class ImportResultDto
{
    public bool Success { get; set; }
    public Dictionary<string, ImportTableResultDto> Tables { get; set; } = new Dictionary<string, ImportTableResultDto>();
    public List<ImportErrorDto> Errors { get; set; } = new List<ImportErrorDto>();
}

/// <summary>Mirrors AiService's ActualsExportController row shape (api/actuals/export) -- raw,
/// unaggregated Actuals rows for the bulk-export page, not the chat's capped summaries.</summary>
public class ActualsExportRowDto
{
    public string CostCenterNumber { get; set; }
    public string CostCenterName { get; set; }
    public string VendorNumber { get; set; }
    public string VendorName { get; set; }
    public string AccountNumber { get; set; }
    public string AccountDescription { get; set; }
    public string ExpenseDescription { get; set; }
    public string SpendCategory { get; set; }
    public string AccountingPeriod { get; set; }
    public int FiscalYear { get; set; }
    public decimal AmountUsd { get; set; }
    public string ContractNumber { get; set; }
    public string ServiceCode { get; set; }
    public string AllocatedService { get; set; }
}
}
