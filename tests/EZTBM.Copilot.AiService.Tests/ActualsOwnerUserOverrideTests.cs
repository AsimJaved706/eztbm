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
/// Proves the client's record-level permission requirement: a user can see a specific Actuals
/// row even outside their cost-center/service scope if they are personally the row's
/// OwnerUserId. See LocalDbFixture's class doc comment for the seeded owner rows (Bob owns a row
/// in CC100 FY2025, which he has no cost-center scope for; Beth owns a row in CC200 FY2023,
/// despite having zero Cost-Center/Service scope at all as a Business-Unit-Owner-only user).
/// </summary>
public class ActualsOwnerUserOverrideTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly GetActualsSummaryTool _tool;

    public ActualsOwnerUserOverrideTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        var connFactory = TestHelpers.ConnectionFactory(fixture);
        _tool = new GetActualsSummaryTool(connFactory, new ActualsAuthorizationResolver(connFactory));
    }

    private ToolContext BobCtx() => new ToolContext(_fixture.CompanyAId, _fixture.BobUserId,
        new[] { "Cost Center Owner" }, new[] { _fixture.Cc200Id }, Array.Empty<int>());

    private ToolContext AliceCtx() => new ToolContext(_fixture.CompanyAId, _fixture.AliceUserId,
        new[] { "Cost Center Owner" }, new[] { _fixture.Cc100Id }, Array.Empty<int>());

    private ToolContext BethCtx() => new ToolContext(_fixture.CompanyAId, _fixture.BethUserId,
        new[] { "Business Unit Owner" }, Array.Empty<int>(), Array.Empty<int>());

    [Fact]
    public async Task ExecuteAsync_OutOfScopeCostCenter_ButOwnsARecordThere_SeesOnlyOwnedRows()
    {
        // Bob doesn't own CC100 (he owns CC200), but he personally owns a $75 row inside CC100
        // for FY2025. He should see that $75 -- not denied, and not any of Alice's other CC100
        // data (there is none for FY2025, but the point is the filter is AND'd to his own rows).
        var result = await _tool.ExecuteAsync(BobCtx(), TestHelpers.Args(@"{""cost_center"":""CC100"",""fiscal_year"":2025}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(75m, doc["total"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_OutOfScopeCostCenter_SameYearOwnsNothing_ReturnsZeroNotDenied()
    {
        // Bob owns a row in CC100 (FY2025), which is what grants him RestrictToOwnedOnly access
        // to that specific cost center at all. Once granted, a different year within that same
        // cost center where he happens to own nothing is a genuine "$0" answer -- exactly how an
        // in-scope user asking about a year with no data gets $0, not a denial. The override
        // never becomes a blanket grant to the whole cost center (he still only ever sees his OWN
        // rows there, never Alice's), but it also doesn't flip back to not_authorized just
        // because one particular year happens to be empty.
        var result = await _tool.ExecuteAsync(BobCtx(), TestHelpers.Args(@"{""cost_center"":""CC100"",""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(0m, doc["total"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_CostCenterWithNoConnectionAtAll_StillNotAuthorized()
    {
        // Genuine negative control: Alice has no scope over CC200 and has never owned a single
        // row anywhere in the fixture -- this must still be flatly denied, proving the override
        // only ever helps someone who actually owns something, never a blanket relaxation.
        var result = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""cost_center"":""CC200"",""fiscal_year"":2024}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }

    [Fact]
    public async Task ExecuteAsync_InScopeCostCenter_StillSeesOthersOwnedRowsToo_OwnershipNeverRestricts()
    {
        // Alice has full legitimate access to CC100. Bob's $75 owned row sitting inside CC100
        // (FY2025) must still show up in Alice's view -- the OwnerUserId column only ever grants
        // extra access to the owner, it never restricts the normal in-scope view for anyone else.
        var result = await _tool.ExecuteAsync(AliceCtx(), TestHelpers.Args(@"{""cost_center"":""CC100"",""fiscal_year"":2025}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(75m, doc["total"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_ZeroScopeUser_OwnsARecordSomewhere_NoLongerFlatlyDenied()
    {
        // Beth is a Business-Unit-Owner-only user -- previously always not_authorized for every
        // Actuals question, with no exceptions. She now owns one row (CC100 FY2026, $150) despite
        // having zero Cost-Center/Service scope at all.
        var result = await _tool.ExecuteAsync(BethCtx(), TestHelpers.Args(@"{""fiscal_year"":2026}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(150m, doc["total"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_ZeroScopeUser_OwnsNothingInThisYear_ReturnsZeroNotDenied()
    {
        // Same reasoning as the CC100 case above: once Beth has ANY ownership basis anywhere
        // (FY2026), a different year where she happens to own nothing (FY2024) is a genuine "$0"
        // answer, not a denial -- consistent with how every other authorized user already
        // behaves for a zero-data year.
        var result = await _tool.ExecuteAsync(BethCtx(), TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(0m, doc["total"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_ZeroScopeUser_OwnsNothingAnywhere_StillNotAuthorized()
    {
        // Genuine negative control: a zero-scope user who has never owned a single record
        // anywhere (synthetic UserId that owns nothing) must still be flatly denied -- the
        // override only ever helps someone who actually owns something, somewhere, ever.
        var neverOwnsAnythingCtx = new ToolContext(_fixture.CompanyAId, 999_999_999,
            new[] { "Business Unit Owner" }, Array.Empty<int>(), Array.Empty<int>());

        var result = await _tool.ExecuteAsync(neverOwnsAnythingCtx, TestHelpers.Args(@"{""fiscal_year"":2024}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }
}
}
