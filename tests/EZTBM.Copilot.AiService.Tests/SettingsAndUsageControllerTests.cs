using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

using Dapper;
using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Config;
using EZTBM.Copilot.AiService.Controllers;
using EZTBM.Copilot.AiService.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace EZTBM.Copilot.AiService.Tests
{

/// <summary>
/// Proves the one deliberate deviation in the Settings/Usage plan (plan section "Decisions
/// confirmed with the user"): SettingsController is admin-only but NOT company-scoped (any CIO
/// from any company may read/write the single deployment-wide Anthropic API key), while
/// UsageController IS company-scoped like UserAdminController/LogsController (an admin only ever
/// sees their own company's spend).
/// </summary>
public class SettingsAndUsageControllerTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly SettingsController _settingsController;
    private readonly UsageController _usageController;

    public SettingsAndUsageControllerTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        var connFactory = TestHelpers.ConnectionFactory(fixture);
        var scopeLoader = new UserScopeLoader(connFactory);

        // Each test constructs its own EphemeralDataProtectionProvider (fresh in-memory key),
        // but the underlying AppSettings table is shared across every test in this class --
        // clear it first so a ciphertext written under a previous test's ephemeral key never
        // gets read back here (it would fail to decrypt under this test's key).
        using (var conn = connFactory.Create())
            conn.Execute("DELETE FROM AppSettings WHERE [Key] IN ('AnthropicApiKey', 'AnthropicModel')");

        var appSettingsRepo = new AppSettingsRepository(connFactory);
        var configuration = new ConfigurationBuilder().Build();
        var options = Options.Create(new OrchestrationOptions());
        var settingsProvider = new AiSettingsProvider(appSettingsRepo, configuration, options, new EphemeralDataProtectionProvider());

        _settingsController = new SettingsController(settingsProvider, scopeLoader);
        _usageController = new UsageController(new UsageRepository(connFactory), scopeLoader);
    }

    [Fact]
    public async Task Settings_Get_AdminFromCompanyA_Allowed()
    {
        var result = await _settingsController.Get(_fixture.CioUserId, CancellationToken.None);
        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task Settings_Get_AdminFromCompanyB_AlsoAllowed_NoCompanyCheck()
    {
        // The deliberate deviation: a Company B CIO can read the same deployment-wide setting.
        var result = await _settingsController.Get(_fixture.CioBUserId, CancellationToken.None);
        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task Settings_Get_NonAdmin_Forbidden()
    {
        var result = await _settingsController.Get(_fixture.AliceUserId, CancellationToken.None);
        var status = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal(403, status.StatusCode);
    }

    [Fact]
    public async Task Settings_Put_AdminFromEitherCompany_BothAllowed()
    {
        var putA = await _settingsController.Put(new SaveSettingsRequest(_fixture.CioUserId, "sk-ant-test-key-aaaa", null), CancellationToken.None);
        Assert.IsType<OkResult>(putA);

        var putB = await _settingsController.Put(new SaveSettingsRequest(_fixture.CioBUserId, null, "claude-custom"), CancellationToken.None);
        Assert.IsType<OkResult>(putB);
    }

    [Fact]
    public async Task Usage_Get_AdminOwnCompany_Allowed()
    {
        var result = await _usageController.Get(_fixture.CompanyAId, _fixture.CioUserId, days: 30);
        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task Usage_Get_AdminRequestingAnotherCompany_Forbidden()
    {
        // Unlike Settings, Usage IS company-scoped -- a Company A CIO may not read Company B's usage.
        var result = await _usageController.Get(_fixture.CompanyBId, _fixture.CioUserId, days: 30);
        var status = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal(403, status.StatusCode);
    }

    [Fact]
    public async Task Usage_Get_NonAdmin_Forbidden()
    {
        var result = await _usageController.Get(_fixture.CompanyAId, _fixture.AliceUserId, days: 30);
        var status = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal(403, status.StatusCode);
    }
}
}
