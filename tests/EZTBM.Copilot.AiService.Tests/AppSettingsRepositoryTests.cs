using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

using EZTBM.Copilot.AiService.Data;

namespace EZTBM.Copilot.AiService.Tests
{

public class AppSettingsRepositoryTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly AppSettingsRepository _repo;

    public AppSettingsRepositoryTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        _repo = new AppSettingsRepository(TestHelpers.ConnectionFactory(fixture));
    }

    [Fact]
    public async Task GetAsync_UnknownKey_ReturnsNull()
    {
        var row = await _repo.GetAsync($"NoSuchKey_{Guid.NewGuid():N}");
        Assert.Null(row);
    }

    [Fact]
    public async Task SetThenGet_RoundTripsInsert()
    {
        var key = $"TestKey_{Guid.NewGuid():N}";

        await _repo.SetAsync(key, "hello", isEncrypted: false, _fixture.CioUserId);
        var row = await _repo.GetAsync(key);

        Assert.NotNull(row);
        Assert.Equal("hello", row.Value);
        Assert.False(row.IsEncrypted);
        Assert.Equal(_fixture.CioUserId, row.UpdatedByUserId);
    }

    [Fact]
    public async Task SetTwice_UpdatesInPlace_UpsertDoesNotDuplicate()
    {
        var key = $"TestKey_{Guid.NewGuid():N}";

        await _repo.SetAsync(key, "first", isEncrypted: true, _fixture.AliceUserId);
        await _repo.SetAsync(key, "second", isEncrypted: true, _fixture.BobUserId);

        var row = await _repo.GetAsync(key);
        Assert.Equal("second", row.Value);
        Assert.True(row.IsEncrypted);
        Assert.Equal(_fixture.BobUserId, row.UpdatedByUserId);
    }
}
}
