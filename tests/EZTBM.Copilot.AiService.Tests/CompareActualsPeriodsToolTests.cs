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

public class CompareActualsPeriodsToolTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly CompareActualsPeriodsTool _tool;

    public CompareActualsPeriodsToolTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        var connFactory = TestHelpers.ConnectionFactory(fixture);
        _tool = new CompareActualsPeriodsTool(connFactory, new ActualsAuthorizationResolver(connFactory));
    }

    private ToolContext AliceCtx() => new ToolContext(_fixture.CompanyAId, _fixture.AliceUserId,
        new[] { "Cost Center Owner" }, new[] { _fixture.Cc100Id }, Array.Empty<int>());

    private ToolContext BobCtx() => new ToolContext(_fixture.CompanyAId, _fixture.BobUserId,
        new[] { "Cost Center Owner" }, new[] { _fixture.Cc200Id }, Array.Empty<int>());

    [Fact]
    public async Task ExecuteAsync_AbsAndPctChange_CorrectForOwnedCostCenter()
    {
        // CC100: FY2023 = $800, FY2024 = $1500 -> abs_change = $700, pct_change = 87.5%
        var result = await _tool.ExecuteAsync(AliceCtx(),
            TestHelpers.Args(@"{""fiscal_year_a"":2023,""fiscal_year_b"":2024}"), CancellationToken.None);

        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(800m, doc["total_a"].Value<decimal>());
        Assert.Equal(1500m, doc["total_b"].Value<decimal>());
        Assert.Equal(700m, doc["abs_change"].Value<decimal>());
        Assert.Equal(87.5m, doc["pct_change"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_PctChange_DivideByZeroGuarded_WhenPriorYearIsZero()
    {
        // Bob's CC200 has $0 in FY2023 (no rows) and $500 in FY2024.
        var result = await _tool.ExecuteAsync(BobCtx(),
            TestHelpers.Args(@"{""fiscal_year_a"":2023,""fiscal_year_b"":2024}"), CancellationToken.None);

        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Equal(0m, doc["total_a"].Value<decimal>());
        Assert.Equal(500m, doc["total_b"].Value<decimal>());
        Assert.Equal(500m, doc["abs_change"].Value<decimal>());
        Assert.Equal(JTokenType.Null, doc["pct_change"].Type);
            }
}

    [Fact]
    public async Task ExecuteAsync_GroupedByVendor_OrdersIncreasesAndDecreases()
    {
        // CC200 FY2023 has no rows at all; FY2024 has Umbrella $200 and Initech $300.
        // Both are increases (from 0); Initech's delta ($300) should rank above Umbrella's ($200).
        var result = await _tool.ExecuteAsync(BobCtx(),
            TestHelpers.Args(@"{""fiscal_year_a"":2023,""fiscal_year_b"":2024,""group_by"":""vendor""}"), CancellationToken.None);

        var doc = JObject.Parse(result.StatusJson);
        {
        var increases = doc["breakdown"]["biggest_increases"].Children().ToArray();

        Assert.Equal("Initech", increases[0]["group"].Value<string>());
        Assert.Equal(300m, increases[0]["delta"].Value<decimal>());
        Assert.Equal("Umbrella", increases[1]["group"].Value<string>());
        Assert.Equal(200m, increases[1]["delta"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_OutOfScopeCostCenter_ReturnsNotAuthorizedNoLeak()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(),
            TestHelpers.Args(@"{""cost_center"":""CC200"",""fiscal_year_a"":2023,""fiscal_year_b"":2024}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }
}
}
