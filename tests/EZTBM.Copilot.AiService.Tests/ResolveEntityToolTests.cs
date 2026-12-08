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

public class ResolveEntityToolTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly ResolveEntityTool _tool;

    public ResolveEntityToolTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        _tool = new ResolveEntityTool(TestHelpers.ConnectionFactory(fixture));
    }

    private ToolContext CtxFor(int companyId) => new ToolContext(companyId, 0, Array.Empty<string>(), Array.Empty<int>(), Array.Empty<int>());

    [Fact]
    public async Task ExecuteAsync_CostCenter_OnlyMatchesWithinCompany()
    {
        // CC100/CC200 belong to Company A; searching as Company B must not find them.
        var result = await _tool.ExecuteAsync(CtxFor(_fixture.CompanyBId), TestHelpers.Args(@"{""name"":""CC100"",""type"":""cost_center""}"), CancellationToken.None);

        var doc = JObject.Parse(result.StatusJson);
        {
        Assert.Empty(doc["matches"].Children());
            }
}

    [Fact]
    public async Task ExecuteAsync_CostCenter_MatchesWithinOwnCompany()
    {
        var result = await _tool.ExecuteAsync(CtxFor(_fixture.CompanyAId), TestHelpers.Args(@"{""name"":""CC100"",""type"":""cost_center""}"), CancellationToken.None);

        var doc = JObject.Parse(result.StatusJson);
        {
        var matches = doc["matches"].Children().ToArray();
        Assert.Single(matches);
        Assert.Equal("CC100", matches[0]["number"].Value<string>());
            }
}

    [Fact]
    public async Task ExecuteAsync_Vendor_ExcludesVendorsOnlyAppearingInAnotherCompanysActuals()
    {
        // "Zcorp" (V5) only appears in Company B's Actuals -> must not resolve for Company A.
        var resultA = await _tool.ExecuteAsync(CtxFor(_fixture.CompanyAId), TestHelpers.Args(@"{""name"":""Zcorp"",""type"":""vendor""}"), CancellationToken.None);
        var docA = JObject.Parse(resultA.StatusJson);
        {
        Assert.Empty(docA["matches"].Children());

        var resultB = await _tool.ExecuteAsync(CtxFor(_fixture.CompanyBId), TestHelpers.Args(@"{""name"":""Zcorp"",""type"":""vendor""}"), CancellationToken.None);
        var docB = JObject.Parse(resultB.StatusJson);
        {
        Assert.Single(docB["matches"].Children());
                    }
}
}

    [Fact]
    public async Task ExecuteAsync_Vendor_AcmeOnlyResolvesForCompanyThatHasItInActuals()
    {
        // "Acme" (V1) only appears in Company A's Actuals.
        var resultA = await _tool.ExecuteAsync(CtxFor(_fixture.CompanyAId), TestHelpers.Args(@"{""name"":""Acme"",""type"":""vendor""}"), CancellationToken.None);
        var docA = JObject.Parse(resultA.StatusJson);
        {
        Assert.Single(docA["matches"].Children());

        var resultB = await _tool.ExecuteAsync(CtxFor(_fixture.CompanyBId), TestHelpers.Args(@"{""name"":""Acme"",""type"":""vendor""}"), CancellationToken.None);
        var docB = JObject.Parse(resultB.StatusJson);
        {
        Assert.Empty(docB["matches"].Children());
                    }
}
}
}
}
