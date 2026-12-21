using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using EZTBM.Copilot.Web.Models;

namespace EZTBM.Copilot.Web.Services
{

/// <summary>
/// Typed HttpClient wrapper around the AiService HTTP API (plan section 5 / brief 2.1). This is
/// the ONLY place the Web app talks to AiService — the browser never calls AiService directly,
/// and this project has no DB or AI package references at all. Registered via
/// AddHttpClient&lt;AiServiceClient&gt; in Program.cs, which sets BaseAddress from
/// AiService:BaseUrl and the X-Api-Key header from AiService:ApiKey (must match the value
/// configured on the AiService side — see the user-secrets commands in the README/report).
///
/// Uses raw HttpClient + Newtonsoft.Json rather than the System.Net.Http.Json extension methods
/// (GetFromJsonAsync etc.), which don't exist before .NET Core 3.0 -- see ASSUMPTIONS.md for the
/// .NET Core 2.0 migration notes.
/// </summary>
public class AiServiceClient
{
    private readonly HttpClient _http;

    public AiServiceClient(HttpClient http)
    {
        _http = http;
    }

    private async Task<T> GetJsonAsync<T>(string url, CancellationToken ct)
    {
        var response = await _http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync();
        return JsonConvert.DeserializeObject<T>(json);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string url, object body, CancellationToken ct)
    {
        var content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
        return await _http.PostAsync(url, content, ct);
    }

    private async Task<HttpResponseMessage> PutJsonAsync(string url, object body, CancellationToken ct)
    {
        var content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
        return await _http.PutAsync(url, content, ct);
    }

    public async Task<IReadOnlyList<CompanyDto>> GetCompaniesAsync(CancellationToken ct = default(CancellationToken))
    {
        var result = await GetJsonAsync<List<CompanyDto>>("api/companies", ct);
        return result ?? new List<CompanyDto>();
    }

    public async Task<IReadOnlyList<UserDto>> GetUsersAsync(int companyId, CancellationToken ct = default(CancellationToken))
    {
        var result = await GetJsonAsync<List<UserDto>>($"api/users?companyId={companyId}", ct);
        return result ?? new List<UserDto>();
    }

    public async Task<IReadOnlyList<ConversationDto>> GetConversationsAsync(int userId, CancellationToken ct = default(CancellationToken))
    {
        var result = await GetJsonAsync<List<ConversationDto>>($"api/conversations?userId={userId}", ct);
        return result ?? new List<ConversationDto>();
    }

    public async Task<IReadOnlyList<MessageDto>> GetMessagesAsync(Guid conversationId, int userId, CancellationToken ct = default(CancellationToken))
    {
        var result = await GetJsonAsync<List<MessageDto>>(
            $"api/conversations/{conversationId}/messages?userId={userId}", ct);
        return result ?? new List<MessageDto>();
    }

    public async Task<ChatResponseDto> ChatAsync(int userId, Guid? conversationId, string message, CancellationToken ct = default(CancellationToken))
    {
        var body = new { userId, conversationId, message };
        var response = await PostJsonAsync("api/chat", body, ct);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync();
        var result = JsonConvert.DeserializeObject<ChatResponseDto>(json);
        if (result == null) throw new InvalidOperationException("AiService returned an empty chat response.");
        return result;
    }

    public async Task<PagedResultDto<AiRequestLogRowDto>> GetLogsAsync(
        int requestingUserId, Guid? requestId, Guid? conversationId, int page,
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default(CancellationToken))
    {
        var query = $"api/logs?requestingUserId={requestingUserId}&page={page}";
        if (requestId.HasValue) query += $"&requestId={requestId.Value}";
        if (conversationId.HasValue) query += $"&conversationId={conversationId.Value}";
        query += DateRangeQuery(fromDate, toDate);

        var result = await GetJsonAsync<PagedResultDto<AiRequestLogRowDto>>(query, ct);
        return result ?? new PagedResultDto<AiRequestLogRowDto>();
    }

    public async Task<PagedResultDto<ApiCallLogRowDto>> GetApiCallLogsAsync(
        int requestingUserId, Guid? requestId, Guid? conversationId, int page,
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default(CancellationToken))
    {
        var query = $"api/apicalllogs?requestingUserId={requestingUserId}&page={page}";
        if (requestId.HasValue) query += $"&requestId={requestId.Value}";
        if (conversationId.HasValue) query += $"&conversationId={conversationId.Value}";
        query += DateRangeQuery(fromDate, toDate);

        var result = await GetJsonAsync<PagedResultDto<ApiCallLogRowDto>>(query, ct);
        return result ?? new PagedResultDto<ApiCallLogRowDto>();
    }

    public async Task<IReadOnlyList<ApiCallLogRowDto>> GetApiCallLogsExportAsync(
        int requestingUserId, Guid? requestId, Guid? conversationId,
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default(CancellationToken))
    {
        var query = $"api/apicalllogs/export?requestingUserId={requestingUserId}";
        if (requestId.HasValue) query += $"&requestId={requestId.Value}";
        if (conversationId.HasValue) query += $"&conversationId={conversationId.Value}";
        query += DateRangeQuery(fromDate, toDate);

        var result = await GetJsonAsync<List<ApiCallLogRowDto>>(query, ct);
        return result ?? new List<ApiCallLogRowDto>();
    }

    public async Task<IReadOnlyList<AiRequestLogRowDto>> GetLogsExportAsync(
        int requestingUserId, Guid? requestId, Guid? conversationId,
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default(CancellationToken))
    {
        var query = $"api/logs/export?requestingUserId={requestingUserId}";
        if (requestId.HasValue) query += $"&requestId={requestId.Value}";
        if (conversationId.HasValue) query += $"&conversationId={conversationId.Value}";
        query += DateRangeQuery(fromDate, toDate);

        var result = await GetJsonAsync<List<AiRequestLogRowDto>>(query, ct);
        return result ?? new List<AiRequestLogRowDto>();
    }

    public async Task<IReadOnlyList<ActualsExportRowDto>> GetActualsExportAsync(
        int requestingUserId, int fiscalYear, string costCenter = null,
        decimal? minAmount = null, string nameContains = null, CancellationToken ct = default(CancellationToken))
    {
        var query = $"api/actuals/export?requestingUserId={requestingUserId}&fiscalYear={fiscalYear}";
        if (!string.IsNullOrWhiteSpace(costCenter)) query += $"&costCenter={Uri.EscapeDataString(costCenter)}";
        if (minAmount.HasValue) query += $"&minAmount={minAmount.Value}";
        if (!string.IsNullOrWhiteSpace(nameContains)) query += $"&nameContains={Uri.EscapeDataString(nameContains)}";

        var result = await GetJsonAsync<List<ActualsExportRowDto>>(query, ct);
        return result ?? new List<ActualsExportRowDto>();
    }

    private static string DateRangeQuery(DateTime? fromDate, DateTime? toDate)
    {
        var q = "";
        if (fromDate.HasValue) q += $"&fromDate={Uri.EscapeDataString(fromDate.Value.ToString("o"))}";
        if (toDate.HasValue) q += $"&toDate={Uri.EscapeDataString(toDate.Value.ToString("o"))}";
        return q;
    }

    public async Task<IReadOnlyList<AdminUserDto>> GetAdminUsersAsync(int companyId, int requestingUserId, CancellationToken ct = default(CancellationToken))
    {
        var result = await GetJsonAsync<List<AdminUserDto>>(
            $"api/admin/users?companyId={companyId}&requestingUserId={requestingUserId}", ct);
        return result ?? new List<AdminUserDto>();
    }

    public async Task<ReferenceDataDto> GetReferenceDataAsync(int companyId, int requestingUserId, CancellationToken ct = default(CancellationToken))
    {
        var result = await GetJsonAsync<ReferenceDataDto>(
            $"api/admin/reference-data?companyId={companyId}&requestingUserId={requestingUserId}", ct);
        return result ?? new ReferenceDataDto(new List<CostCenterOptionDto>(), new List<ServiceOptionDto>(), new List<BusinessUnitOptionDto>());
    }

    public async Task<(bool Success, string Error, int? UserId)> CreateUserAsync(
        int companyId, int requestingUserId, SaveUserRequestDto request, CancellationToken ct = default(CancellationToken))
    {
        var body = new
        {
            requestingUserId, companyId, request.Name, request.Roles,
            request.CostCenterIds, request.ServiceIds, request.BusinessUnitIds
        };
        var response = await PostJsonAsync("api/admin/users", body, ct);
        return await ReadSaveResultAsync(response);
    }

    public async Task<(bool Success, string Error, int? UserId)> UpdateUserAsync(
        int userId, int requestingUserId, SaveUserRequestDto request, CancellationToken ct = default(CancellationToken))
    {
        var body = new
        {
            requestingUserId, request.Name, request.Roles,
            request.CostCenterIds, request.ServiceIds, request.BusinessUnitIds
        };
        var response = await PutJsonAsync($"api/admin/users/{userId}", body, ct);
        return await ReadSaveResultAsync(response);
    }

    public async Task<bool> SetUserActiveAsync(int userId, int requestingUserId, bool isActive, CancellationToken ct = default(CancellationToken))
    {
        var body = new { requestingUserId, isActive };
        var response = await PostJsonAsync($"api/admin/users/{userId}/active", body, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<SettingsDto> GetSettingsAsync(int requestingUserId, CancellationToken ct = default(CancellationToken))
    {
        var result = await GetJsonAsync<SettingsDto>(
            $"api/admin/settings?requestingUserId={requestingUserId}", ct);
        return result ?? new SettingsDto(false, null, "");
    }

    public async Task<bool> SaveSettingsAsync(int requestingUserId, SaveSettingsRequestDto request, CancellationToken ct = default(CancellationToken))
    {
        var body = new { requestingUserId, request.ApiKey, request.Model };
        var response = await PutJsonAsync("api/admin/settings", body, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<UsageReportDto> GetUsageAsync(
        int companyId, int requestingUserId, int days,
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default(CancellationToken))
    {
        var query = $"api/admin/usage?companyId={companyId}&requestingUserId={requestingUserId}&days={days}";
        query += DateRangeQuery(fromDate, toDate);
        var result = await GetJsonAsync<UsageReportDto>(query, ct);
        return result ?? new UsageReportDto(new UsageSummaryDto(0, 0, 0m), new List<UsageByUserDto>(), new List<UsageByDayDto>());
    }

    /// <summary>
    /// Posts an uploaded Excel file to AiService's super-admin import endpoint as multipart/form-data
    /// (the one call this client makes that isn't plain JSON -- see AiService's
    /// Controllers/DataImportController.cs). Returns the parsed ImportResultDto on both 200 (import
    /// ran, Success may still be false with a populated Errors list) and 403 (caller trusts the
    /// Web-side AdminAuthFilter gate, but AiService re-checks independently); other failures throw.
    /// </summary>
    public async Task<ImportResultDto> UploadDataImportAsync(
        Stream file, string fileName, int requestingUserId, CancellationToken ct = default(CancellationToken))
    {
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new StringContent(requestingUserId.ToString()), "requestingUserId");
            var fileContent = new StreamContent(file);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(fileContent, "file", fileName);

            var response = await _http.PostAsync("api/admin/data-import", form, ct);

            if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
                return new ImportResultDto { Success = false, Errors = { new ImportErrorDto { Sheet = "", Row = 0, Message = "Not authorized." } } };

            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<ImportResultDto>(json) ?? new ImportResultDto { Success = false };
        }
    }

    private static async Task<(bool Success, string Error, int? UserId)> ReadSaveResultAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            var json = await response.Content.ReadAsStringAsync();
            var ok = JObject.Parse(json);
            JToken idProp;
            var userId = ok.TryGetValue("userId", out idProp) && idProp.Type != JTokenType.Null ? idProp.Value<int?>() : null;
            return (true, null, userId);
        }

        var error = await response.Content.ReadAsStringAsync();
        return (false, error, null);
    }
}

/// <summary>Attaches the inter-service X-Api-Key header to every AiServiceClient request (AddHttpClient configuration delegate in Program.cs uses this directly instead of a separate DelegatingHandler, to keep the wiring in one place).</summary>
public static class AiServiceClientConfiguration
{
    public static void Configure(HttpClient client, IConfiguration configuration)
    {
        var baseUrl = configuration["AiService:BaseUrl"];
        if (string.IsNullOrEmpty(baseUrl)) throw new InvalidOperationException("AiService:BaseUrl is not configured.");
        client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");

        var apiKey = configuration["AiService:ApiKey"] ?? "";
        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }
}
}
