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

public class GetUserAccessSummaryToolTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly GetUserAccessSummaryTool _tool;

    public GetUserAccessSummaryToolTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        _tool = new GetUserAccessSummaryTool(TestHelpers.ConnectionFactory(fixture));
    }

    [Fact]
    public async Task ExecuteAsync_ReturnsExactlySeededScope_ForMultiRoleUser()
    {
        var ctx = new ToolContext(_fixture.CompanyAId, _fixture.MoUserId,
            new[] { "Cost Center Owner", "Service Owner" },
            new[] { _fixture.Cc200Id },
            new[] { _fixture.Svc100Id });

        var result = await _tool.ExecuteAsync(ctx, TestHelpers.Args("{}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        var ccNumbers = doc["cost_centers"].Children()
            .Select(e => e["number"].Value<string>()).ToArray();
        var svcCodes = doc["services"].Children()
            .Select(e => e["code"].Value<string>()).ToArray();

        Assert.Equal(new[] { "CC200" }, ccNumbers);
        Assert.Equal(new[] { "SVC100" }, svcCodes);
            }
}

    [Fact]
    public async Task ExecuteAsync_AlwaysAuthorized_EvenWithEmptyScope()
    {
        var ctx = new ToolContext(_fixture.CompanyAId, _fixture.BethUserId,
            new[] { "Business Unit Owner" }, Array.Empty<int>(), Array.Empty<int>());

        var result = await _tool.ExecuteAsync(ctx, TestHelpers.Args("{}"), CancellationToken.None);

        Assert.True(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Empty(doc["cost_centers"].Children());
        Assert.Empty(doc["services"].Children());
            }
}
}
}
