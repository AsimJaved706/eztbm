using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

using Dapper;
using EZTBM.Copilot.AiService.Config;
using EZTBM.Copilot.AiService.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace EZTBM.Copilot.AiService.Tests
{

/// <summary>
/// Protect/Unprotect round-trip using the built-in, in-memory EphemeralDataProtectionProvider
/// (standard for this kind of unit test -- no new package, no real key ring on disk). Also
/// covers the DB-first/config-fallback behaviour plan section 2 describes.
/// </summary>
public class AiSettingsProviderTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;

    public AiSettingsProviderTests(LocalDbFixture fixture)
    {
        _fixture = fixture;

        // AiSettingsProvider always writes to the fixed keys "AnthropicApiKey"/"AnthropicModel" --
        // reset them before every test so tests sharing this class's LocalDbFixture don't see
        // each other's writes (xUnit constructs a fresh test-class instance per [Fact], but the
        // fixture's underlying database is shared across the whole class).
        using (var conn = TestHelpers.ConnectionFactory(fixture).Create())
        {
        conn.Execute("DELETE FROM AppSettings WHERE [Key] IN ('AnthropicApiKey', 'AnthropicModel')");
            }
}

    private AiSettingsProvider MakeProvider(string configApiKey = null, string configModel = "claude-sonnet-5-5")
    {
        var repo = new AppSettingsRepository(TestHelpers.ConnectionFactory(_fixture));
        var configData = new Dictionary<string, string>();
        if (configApiKey != null) configData["ANTHROPIC_API_KEY"] = configApiKey;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configData).Build();
        var options = Options.Create(new OrchestrationOptions { Model = configModel });
        var dataProtectionProvider = new EphemeralDataProtectionProvider();
        return new AiSettingsProvider(repo, configuration, options, dataProtectionProvider);
    }

    [Fact]
    public async Task GetApiKeyAsync_NoDbRow_FallsBackToConfiguration()
    {
        var provider = MakeProvider(configApiKey: "sk-ant-from-config");
        Assert.Equal("sk-ant-from-config", await provider.GetApiKeyAsync());
    }

    [Fact]
    public async Task SetThenGetApiKeyAsync_RoundTripsThroughProtectUnprotect()
    {
        var provider = MakeProvider(configApiKey: "sk-ant-from-config");

        await provider.SetApiKeyAsync("sk-ant-real-secret-12345", _fixture.CioUserId);
        var key = await provider.GetApiKeyAsync();

        Assert.Equal("sk-ant-real-secret-12345", key);
    }

    [Fact]
    public async Task HasApiKeyAsync_NoDbRowNoConfig_IsFalse()
    {
        var provider = MakeProvider(configApiKey: null);
        Assert.False(await provider.HasApiKeyAsync());
    }

    [Fact]
    public async Task HasApiKeyAsync_AfterSet_IsTrue()
    {
        var provider = MakeProvider();
        await provider.SetApiKeyAsync("sk-ant-another-secret", _fixture.CioUserId);
        Assert.True(await provider.HasApiKeyAsync());
    }

    [Fact]
    public async Task GetModelAsync_NoDbRow_FallsBackToOrchestrationOptions()
    {
        var provider = MakeProvider(configModel: "claude-opus-fallback");
        Assert.Equal("claude-opus-fallback", await provider.GetModelAsync());
    }

    [Fact]
    public async Task SetThenGetModelAsync_RoundTrips()
    {
        var provider = MakeProvider();
        await provider.SetModelAsync("claude-custom-model", _fixture.CioUserId);
        Assert.Equal("claude-custom-model", await provider.GetModelAsync());
    }

    [Fact]
    public void Mask_ShowsOnlyLastFourCharacters()
    {
        var masked = AiSettingsProvider.Mask("sk-ant-real-secret-12345");
        Assert.Equal("sk-ant-...2345", masked);
        Assert.DoesNotContain("real-secret", masked);
    }
}
}
