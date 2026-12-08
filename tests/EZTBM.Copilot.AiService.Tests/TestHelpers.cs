using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

using Newtonsoft.Json.Linq;
using EZTBM.Copilot.AiService.Data;
using EZTBM.Copilot.AiService.Tools;

namespace EZTBM.Copilot.AiService.Tests
{

public static class TestHelpers
{
    public static JObject Args(string json) => JObject.Parse(json);

    public static IDbConnectionFactory ConnectionFactory(LocalDbFixture fixture) =>
        new DbConnectionFactory(fixture.ConnectionString);

    /// <summary>Asserts the uniform not_authorized shape and nothing else — no data leakage.</summary>
    public static void AssertNotAuthorized(ToolResult result)
    {
        Assert.False(result.Authorized);
        var doc = JObject.Parse(result.StatusJson);
        var props = doc.Properties().Select(p => p.Name).ToArray();
        Assert.Equal(new[] { "status" }, props);
        Assert.Equal("not_authorized", doc.Value<string>("status"));

        // Belt-and-braces: the raw JSON text itself must not contain a "total" field,
        // proving no data was serialized even accidentally.
        Assert.DoesNotContain("\"total\"", result.StatusJson);
    }
}
}
