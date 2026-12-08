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

public class GetActualsBreakdownToolTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly GetActualsBreakdownTool _tool;

    public GetActualsBreakdownToolTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        var connFactory = TestHelpers.ConnectionFactory(fixture);
        _tool = new GetActualsBreakdownTool(connFactory, new ActualsAuthorizationResolver(connFactory));
    }

    private ToolContext AliceCtx() => new ToolContext(_fixture.CompanyAId, _fixture.AliceUserId,
        new[] { "Cost Center Owner" }, new[] { _fixture.Cc100Id }, Array.Empty<int>());

    private ToolContext BobCtx() => new ToolContext(_fixture.CompanyAId, _fixture.BobUserId,
        new[] { "Cost Center Owner" }, new[] { _fixture.Cc200Id }, Array.Empty<int>());

    [Fact]
    public async Task ExecuteAsync_GroupedSums_ReconcileToTotal()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(),
            TestHelpers.Args(@"{""fiscal_year"":2024,""group_by"":""vendor""}"), CancellationToken.None);

        var doc = JObject.Parse(result.StatusJson);
        {
        var total = doc["total"].Value<decimal>();
        var rows = doc["rows"].Children().ToArray();
        var sum = rows.Sum(r => r["amount"].Value<decimal>());

        Assert.Equal(1500m, total);
        Assert.Equal(total, sum);
            }
}

    [Fact]
    public async Task ExecuteAsync_TopNRespected()
    {
        // Bob's CC200 FY2024 has 2 vendor rows (Umbrella $200, Initech $300); top_n=1 keeps only the larger.
        var result = await _tool.ExecuteAsync(BobCtx(),
            TestHelpers.Args(@"{""fiscal_year"":2024,""group_by"":""vendor"",""top_n"":1}"), CancellationToken.None);

        var doc = JObject.Parse(result.StatusJson);
        {
        var rows = doc["rows"].Children().ToArray();
        Assert.Single(rows);
        Assert.Equal("Initech", rows[0]["group"].Value<string>());
        Assert.Equal(300m, rows[0]["amount"].Value<decimal>());
        // total still reflects the full $500, not just the top row
        Assert.Equal(500m, doc["total"].Value<decimal>());
            }
}

    [Fact]
    public async Task ExecuteAsync_GroupByAccount_Works()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(),
            TestHelpers.Args(@"{""fiscal_year"":2024,""group_by"":""account""}"), CancellationToken.None);

        var doc = JObject.Parse(result.StatusJson);
        {
        var rows = doc["rows"].Children().ToArray();
        Assert.Equal(2, rows.Length);
            }
}

    [Fact]
    public async Task ExecuteAsync_OutOfScopeCostCenter_ReturnsNotAuthorizedNoLeak()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(),
            TestHelpers.Args(@"{""cost_center"":""CC200"",""fiscal_year"":2024,""group_by"":""vendor""}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }

    [Fact]
    public async Task ExecuteAsync_CrossCompanyCostCenter_ReturnsNotAuthorizedNoLeak()
    {
        var result = await _tool.ExecuteAsync(AliceCtx(),
            TestHelpers.Args(@"{""cost_center"":""X100"",""fiscal_year"":2024,""group_by"":""vendor""}"), CancellationToken.None);
        TestHelpers.AssertNotAuthorized(result);
    }
}
}
