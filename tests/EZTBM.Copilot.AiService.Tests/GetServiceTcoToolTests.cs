using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

using Newtonsoft.Json.Linq;
using EZTBM.Copilot.AiService.Tools;

namespace EZTBM.Copilot.AiService.Tests
{

/// <summary>
/// Covers get_service_tco's two distinct scope paths (Cost-Center-Owner-shaped vs
/// Service-Owner-shaped) and the "authorized cost center with zero mapped services is a real
/// empty result, not a denial" principle -- directly motivated by the client-shared example
/// where "End-User Computing &amp; Support" had no services mapped to it.
/// </summary>
public class GetServiceTcoToolTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly GetServiceTcoTool _tool;

    public GetServiceTcoToolTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        var connFactory = TestHelpers.ConnectionFactory(fixture);
        _tool = new GetServiceTcoTool(connFactory, new ServiceTcoAuthorizationResolver(connFactory));
    }

    private ToolContext AliceCtx() => new ToolContext(_fixture.CompanyAId, _fixture.AliceUserId,
        new[] { "Cost Center Owner" }, new[] { _fixture.Cc100Id }, Array.Empty<int>());

    private ToolContext BobCtx() => new ToolContext(_fixture.CompanyAId, _fixture.BobUserId,
        new[] { "Cost Center Owner" }, new[] { _fixture.Cc200Id }, Array.Empty<int>());

    private ToolContext SamCtx() => new ToolContext(_fixture.CompanyAId, _fixture.SamUserId,
        new[] { "Service Owner" }, Array.Empty<int>(), new[] { _fixture.Svc100Id });

    private ToolContext CioCtx() => new ToolContext(_fixture.CompanyAId, _fixture.CioUserId,
        new[] { "CIO" }, Array.Empty<int>(), Array.Empty<int>());

    [Fact]
    public async Task ExecuteAsync_CostCenterWithNoMappedServices_ReturnsAuthorizedEmptyNotDenied()
    {
        // Alice is fully authorized for CC100 -- it just has zero services mapped to it. This
        // must come back as a real, authorized empty list, exactly like the client's own
        // "End-User Computing & Support" example, not a not_authorized denial.
        var result = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        Assert.Empty(doc["services"].Children());
        Assert.Equal(0m, doc["total_tco"].Value<decimal>());
    }

    [Fact]
    public async Task ExecuteAsync_CostCenterOwner_SeesMappedServiceWithTco()
    {
        // Bob owns CC200, which has SVC100 mapped to it (DirectCost=100, LaborCost=50,
        // TotalInitialCost left NULL) -- proves the tco = DirectCost + LaborCost fallback calc.
        var result = await _tool.ExecuteAsync(BobCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        var services = doc["services"].Children().ToArray();
        Assert.Single(services);
        Assert.Equal("Hosting", services[0]["service_name"].Value<string>());
        Assert.Equal(150m, services[0]["tco"].Value<decimal>());
        Assert.Equal(150m, doc["total_tco"].Value<decimal>());
    }

    [Fact]
    public async Task ExecuteAsync_ServiceOwnerOnly_SeesOwnServiceByIdRegardlessOfCostCenter()
    {
        // Sam has no cost-center scope at all, only Service-Owner scope over SVC100 directly --
        // proves the ServiceId-based path works independently of the CostCenterNumber path.
        var result = await _tool.ExecuteAsync(SamCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        var services = doc["services"].Children().ToArray();
        Assert.Single(services);
        Assert.Equal("SVC100", services[0]["service_code"].Value<string>());
    }

    [Fact]
    public async Task ExecuteAsync_Cio_SeesAllCompanyServices()
    {
        var result = await _tool.ExecuteAsync(CioCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        Assert.Single(doc["services"].Children());
    }

    [Fact]
    public async Task ExecuteAsync_OutOfScopeCostCenter_ReturnsNotAuthorized()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""cost_center"":""CC200"",""fiscal_year"":2024}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }

    [Fact]
    public async Task ExecuteAsync_ZeroScopeUser_StillNotAuthorized()
    {
        var neverHasScopeCtx = new ToolContext(_fixture.CompanyAId, 999_999_999,
            new[] { "Business Unit Owner" }, Array.Empty<int>(), Array.Empty<int>());

        var result = await _tool.ExecuteAsync(neverHasScopeCtx, TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }
}
}
