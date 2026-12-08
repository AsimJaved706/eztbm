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

public class GetActualsSummaryToolTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly GetActualsSummaryTool _tool;

    public GetActualsSummaryToolTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        var connFactory = TestHelpers.ConnectionFactory(fixture);
        _tool = new GetActualsSummaryTool(connFactory, new ActualsAuthorizationResolver(connFactory));
    }

    private ToolContext AliceCtx() => new ToolContext(_fixture.CompanyAId, _fixture.AliceUserId,
        new[] { "Cost Center Owner" }, new[] { _fixture.Cc100Id }, Array.Empty<int>());

    private ToolContext BobCtx() => new ToolContext(_fixture.CompanyAId, _fixture.BobUserId,
        new[] { "Cost Center Owner" }, new[] { _fixture.Cc200Id }, Array.Empty<int>());

    private ToolContext SamCtx() => new ToolContext(_fixture.CompanyAId, _fixture.SamUserId,
        new[] { "Service Owner" }, Array.Empty<int>(), new[] { _fixture.Svc100Id });

    private ToolContext BethCtx() => new ToolContext(_fixture.CompanyAId, _fixture.BethUserId,
        new[] { "Business Unit Owner" }, Array.Empty<int>(), Array.Empty<int>());

    private ToolContext CioCtx() => new ToolContext(_fixture.CompanyAId, _fixture.CioUserId,
        new[] { "CIO" }, Array.Empty<int>(), Array.Empty<int>());

    [Fact]
    public async Task ExecuteAsync_UsesScopeWhenCostCenterOmitted_CorrectTotalAndShares()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(1500m, doc["total"].Value<decimal>());

        var vendors = doc["top_vendors"].Children().ToArray();
        Assert.Equal(2, vendors.Length);
        Assert.Equal("Acme", vendors[0]["vendor"].Value<string>());
        Assert.Equal(1000m, vendors[0]["amount"].Value<decimal>());
        Assert.Equal(66.7m, vendors[0]["share_of_total"].Value<decimal>());
        Assert.Equal("Globex", vendors[1]["vendor"].Value<string>());
        Assert.Equal(500m, vendors[1]["amount"].Value<decimal>());
        Assert.Equal(33.3m, vendors[1]["share_of_total"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_ExplicitOwnedCostCenter_ReturnsSameTotal()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""cost_center"":""CC100"",""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(1500m, doc["total"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_OutOfScopeCostCenter_SameCompany_ReturnsNotAuthorizedNoLeak()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""cost_center"":""CC200"",""fiscal_year"":2024}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }

    [Fact]
    public async Task ExecuteAsync_CrossCompanyCostCenter_ReturnsIdenticalNotAuthorized()
    {
        // X100 exists, but belongs to Company B. Alice (Company A) must get the identical
        // not_authorized shape as for an out-of-scope same-company CC (no existence leak).
        var outOfScope = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""cost_center"":""CC200"",""fiscal_year"":2024}"), CancellationToken.None);
        var crossCompany = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""cost_center"":""X100"",""fiscal_year"":2024}"), CancellationToken.None);

        TestHelpers.AssertNotAuthorized(outOfScope);
        TestHelpers.AssertNotAuthorized(crossCompany);
        Assert.Equal(outOfScope.StatusJson, crossCompany.StatusJson);
    }

    [Fact]
    public async Task ExecuteAsync_NonexistentCostCenterName_ReturnsNotAuthorized()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""cost_center"":""NoSuchCC"",""fiscal_year"":2024}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }

    [Fact]
    public async Task ExecuteAsync_BusinessUnitOwnerOnly_HasNoCostCenterOrServiceScope()
    {
        // Beth has zero Cost-Center/Service scope (Business Unit Owner is not an Actuals-granting
        // role on its own). She does, per the client's record-level OwnerUserId override, own one
        // Actuals row elsewhere (CC100 FY2026, see LocalDbFixture) -- but FY2024 isn't that row's
        // year, so this still correctly comes back as a real, authorized "$0" rather than a flat
        // denial. See ActualsOwnerUserOverrideTests for the full override behavior coverage,
        // including the genuine not_authorized negative control for a user who owns nothing ever.
        var result = await _tool.ExecuteAsync(BethCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(0m, doc["total"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_ServiceOwnerOnly_ScopesByServiceCodeNotCostCenter()
    {
        // Sam owns SVC100, which maps to the single $200 Umbrella row in CC200 — NOT the
        // $500 total for all of CC200 — proving service-code scoping, not cost-center scoping.
        var result = await _tool.ExecuteAsync(SamCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(200m, doc["total"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_Cio_SeesFullCompanyAcrossAllCostCenters()
    {
        var result = await _tool.ExecuteAsync(CioCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(2000m, doc["total"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_DifferentFiscalYear_ReturnsDifferentTotal()
    {
        var result2023 = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""fiscal_year"":2023}"), CancellationToken.None);
        var doc = JObject.Parse(result2023.StatusJson);
        {
        Assert.Equal(800m, doc["total"].Value<decimal>());
            }
}
}
}
