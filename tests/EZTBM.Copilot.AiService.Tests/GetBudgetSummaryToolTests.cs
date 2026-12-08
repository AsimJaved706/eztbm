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
/// Mirrors GetActualsSummaryToolTests -- same authorization matrix, second data domain. Budget
/// has no ServiceCode column, so there is no Service-Owner-only scoping path to test here (Sam
/// correctly gets no Budget access at all via scope, only via ownership, same as a Business Unit
/// Owner).
/// </summary>
public class GetBudgetSummaryToolTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly GetBudgetSummaryTool _tool;

    public GetBudgetSummaryToolTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        var connFactory = TestHelpers.ConnectionFactory(fixture);
        _tool = new GetBudgetSummaryTool(connFactory, new BudgetAuthorizationResolver(connFactory));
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
    public async Task ExecuteAsync_UsesScopeWhenCostCenterOmitted_CorrectTotal()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        Assert.Equal(1200m, doc["total"].Value<decimal>());

        var vendors = doc["top_vendors"].Children().ToArray();
        Assert.Single(vendors);
        Assert.Equal("Acme", vendors[0]["vendor"].Value<string>());
    }

    [Fact]
    public async Task ExecuteAsync_OutOfScopeCostCenter_ReturnsNotAuthorizedNoLeak()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""cost_center"":""CC200"",""fiscal_year"":2024}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }

    [Fact]
    public async Task ExecuteAsync_ServiceOwnerOnly_NoScopeAtAllOnBudget_ReturnsNotAuthorized()
    {
        // Budget has no ServiceCode column -- Sam's Service-Owner scope grants him nothing here,
        // and he owns no Budget rows, so this is a genuine denial (not a $0).
        var result = await _tool.ExecuteAsync(SamCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }

    [Fact]
    public async Task ExecuteAsync_Cio_SeesFullCompanyAcrossAllCostCenters()
    {
        var result = await _tool.ExecuteAsync(CioCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        Assert.Equal(1600m, doc["total"].Value<decimal>()); // 1200 (CC100) + 400 (CC200)
    }

    [Fact]
    public async Task ExecuteAsync_OutOfScopeCostCenter_ButOwnsARecordThere_SeesOnlyOwnedRows()
    {
        // Bob doesn't own CC100 (he owns CC200), but he personally owns a $90 Budget row inside
        // CC100 for FY2025 -- same OwnerUserId override behavior as Actuals.
        var result = await _tool.ExecuteAsync(BobCtx(), TestHelpers.Args(@"{""cost_center"":""CC100"",""fiscal_year"":2025}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        Assert.Equal(90m, doc["total"].Value<decimal>());
    }

    [Fact]
    public async Task ExecuteAsync_ZeroScopeUser_OwnsNothingAnywhere_StillNotAuthorized()
    {
        var neverOwnsAnythingCtx = new ToolContext(_fixture.CompanyAId, 999_999_999,
            new[] { "Business Unit Owner" }, Array.Empty<int>(), Array.Empty<int>());

        var result = await _tool.ExecuteAsync(neverOwnsAnythingCtx, TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }
}
}
