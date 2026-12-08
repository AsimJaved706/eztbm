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

using EZTBM.Copilot.AiService.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace EZTBM.Copilot.AiService.Config
{

/// <summary>
/// DB-first, config-fallback source for the two settings the Settings admin screen edits
/// (plan section 2 of the Settings/Usage plan): the Anthropic API key (encrypted at rest via
/// ASP.NET Core's built-in Data Protection, never stored or returned in plain text) and the
/// model id override.
///
/// Why Data Protection and not a hand-rolled cipher: IDataProtectionProvider is already part of
/// the ASP.NET Core shared framework (Microsoft.AspNetCore.DataProtection namespace) -- no new
/// NuGet package -- and it already manages key rotation/versioning for us. Protect/Unprotect
/// round-trip correctness is covered by AiSettingsProviderTests using the built-in
/// EphemeralDataProtectionProvider.
///
/// Noted limitation (see ASSUMPTIONS.md): the default Data Protection key ring persists to the
/// local machine (registry/user profile on Windows). Fine for this single-instance PoC; a real
/// multi-instance deployment would need explicit shared key storage
/// (PersistKeysToFileSystem/PersistKeysToAzureBlobStorage etc).
/// </summary>
public class AiSettingsProvider
{
    private const string ApiKeySettingKey = "AnthropicApiKey";
    private const string ModelSettingKey = "AnthropicModel";
    private const string Purpose = "EZTBM.Copilot.AnthropicApiKey";

    private readonly AppSettingsRepository _repo;
    private readonly IConfiguration _configuration;
    private readonly OrchestrationOptions _orchestrationOptions;
    private readonly IDataProtector _protector;

    public AiSettingsProvider(
        AppSettingsRepository repo,
        IConfiguration configuration,
        IOptions<OrchestrationOptions> orchestrationOptions,
        IDataProtectionProvider dataProtectionProvider)
    {
        _repo = repo;
        _configuration = configuration;
        _orchestrationOptions = orchestrationOptions.Value;
        _protector = dataProtectionProvider.CreateProtector(Purpose);
    }

    /// <summary>
    /// Unprotects the stored key if present, else falls back to IConfiguration["ANTHROPIC_API_KEY"]
    /// (user-secrets) so an existing setup keeps working until someone sets it via the UI.
    ///
    /// A stored ciphertext that fails to decrypt (wrong/rotated Data Protection key ring -- e.g.
    /// after a redeploy to a different host/runtime whose key ring doesn't contain the key that
    /// originally encrypted it) is treated the same as "no key set" rather than crashing every
    /// caller of this method. Without this, one unrecoverable DB row would take down every page
    /// that merely checks HasApiKeyAsync (Settings, every chat request), not just actual chat use.
    /// </summary>
    public async Task<string> GetApiKeyAsync(CancellationToken ct = default)
    {
        var row = await _repo.GetAsync(ApiKeySettingKey, ct);
        if (row != null && !string.IsNullOrEmpty(row.Value))
        {
            try
            {
                return _protector.Unprotect(row.Value);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                return _configuration["ANTHROPIC_API_KEY"];
            }
        }

        return _configuration["ANTHROPIC_API_KEY"];
    }

    public async Task SetApiKeyAsync(string rawKey, int updatedByUserId, CancellationToken ct = default)
    {
        var cipherText = _protector.Protect(rawKey);
        await _repo.SetAsync(ApiKeySettingKey, cipherText, isEncrypted: true, updatedByUserId, ct);
    }

    /// <summary>True if either a DB row or a config value provides a key -- used by the Settings GET endpoint to report HasApiKey without ever exposing the key itself.</summary>
    public async Task<bool> HasApiKeyAsync(CancellationToken ct = default) =>
        !string.IsNullOrWhiteSpace(await GetApiKeyAsync(ct));

    public async Task<string> GetModelAsync(CancellationToken ct = default)
    {
        var row = await _repo.GetAsync(ModelSettingKey, ct);
        return (row != null && !string.IsNullOrEmpty(row.Value)) ? row.Value : _orchestrationOptions.Model;
    }

    public async Task SetModelAsync(string model, int updatedByUserId, CancellationToken ct = default) =>
        await _repo.SetAsync(ModelSettingKey, model, isEncrypted: false, updatedByUserId, ct);

    /// <summary>sk-ant-... + last 4 characters -- never the real key.</summary>
    public static string Mask(string rawKey)
    {
        if (rawKey.Length <= 4) return "sk-ant-...";
        return "sk-ant-..." + rawKey.Substring(rawKey.Length - 4);
    }
}
}
