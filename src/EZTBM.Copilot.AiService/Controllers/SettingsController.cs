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

using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Config;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.AiService.Controllers
{

public class SettingsResponse
{
    public bool HasApiKey { get; }
    public string MaskedApiKey { get; }
    public string Model { get; }

    public SettingsResponse(bool HasApiKey, string MaskedApiKey, string Model)
    {
        this.HasApiKey = HasApiKey;
        this.MaskedApiKey = MaskedApiKey;
        this.Model = Model;
    }
}

public class SaveSettingsRequest
{
    public int RequestingUserId { get; }
    public string ApiKey { get; }
    public string Model { get; }

    public SaveSettingsRequest(int RequestingUserId, string ApiKey, string Model)
    {
        this.RequestingUserId = RequestingUserId;
        this.ApiKey = ApiKey;
        this.Model = Model;
    }
}

/// <summary>
/// Settings admin screen (plan section 2 of the Settings/Usage plan) -- CIO/TBM Admin only, but
/// deliberately NOT company-scoped: the Anthropic API key is a single deployment-wide secret
/// shared by every company in this PoC (there is only one Claude account behind the whole app),
/// so any admin from any company may view/update it. This is the one place in the admin surface
/// that intentionally differs from the strict "own company only" model used by
/// UserAdminController/UsageController -- called out here and in the Settings view itself.
/// </summary>
[Route("api/admin/settings")]
public class SettingsController : ControllerBase
{
    private readonly AiSettingsProvider _settings;
    private readonly UserScopeLoader _scopeLoader;

    public SettingsController(AiSettingsProvider settings, UserScopeLoader scopeLoader)
    {
        _settings = settings;
        _scopeLoader = scopeLoader;
    }

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] int requestingUserId, CancellationToken ct)
    {
        try
        {
            await RequireAdminAsync(requestingUserId);

            var hasKey = await _settings.HasApiKeyAsync(ct);
            string masked = null;
            if (hasKey)
            {
                var key = await _settings.GetApiKeyAsync(ct);
                masked = AiSettingsProvider.Mask(key);
            }

            var model = await _settings.GetModelAsync(ct);
            return Ok(new SettingsResponse(hasKey, masked, model));
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }

    /// <summary>Blank/omitted ApiKey leaves the stored key untouched (so Model can be changed alone); same for Model.</summary>
    [HttpPut]
    public async Task<IActionResult> Put([FromBody] SaveSettingsRequest request, CancellationToken ct)
    {
        try
        {
            await RequireAdminAsync(request.RequestingUserId);

            if (!string.IsNullOrWhiteSpace(request.ApiKey))
                await _settings.SetApiKeyAsync(request.ApiKey.Trim(), request.RequestingUserId, ct);

            if (!string.IsNullOrWhiteSpace(request.Model))
                await _settings.SetModelAsync(request.Model.Trim(), request.RequestingUserId, ct);

            return Ok();
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }

    private async Task RequireAdminAsync(int requestingUserId)
    {
        var scope = await _scopeLoader.LoadAsync(requestingUserId);
        if (!scope.IsAdmin) throw new UnauthorizedAccessException();
    }
}
}
