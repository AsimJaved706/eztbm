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

public class UserAdminRepositoryTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly UserAdminRepository _repo;

    public UserAdminRepositoryTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        _repo = new UserAdminRepository(TestHelpers.ConnectionFactory(fixture));
    }

    [Fact]
    public async Task CreateUserAsync_ValidInput_CreatesUserWithRolesAndOwnCompanyScope()
    {
        var result = await _repo.CreateUserAsync(
            _fixture.CompanyAId, "Priya",
            new[] { "Cost Center Owner", "Service Owner" },
            new[] { _fixture.Cc100Id }, new[] { _fixture.Svc100Id }, Array.Empty<int>());

        Assert.True(result.Success);
        Assert.NotNull(result.UserId);

        var users = await _repo.GetUsersAsync(_fixture.CompanyAId);
        var created = Assert.Single(users, u => u.UserId == result.UserId);

        Assert.Equal("Priya", created.Name);
        Assert.True(created.IsActive);
        Assert.Equal(new[] { "Cost Center Owner", "Service Owner" }, created.Roles.OrderBy(r => r));
        Assert.Equal(new[] { _fixture.Cc100Id }, created.CostCenterIds);
        Assert.Equal(new[] { _fixture.Svc100Id }, created.ServiceIds);
        Assert.Empty(created.BusinessUnitIds);
    }

    [Fact]
    public async Task CreateUserAsync_CrossCompanyCostCenterId_SilentlyRejectedNotAttached()
    {
        // X100 belongs to Company B; creating a Company A user with it must NOT attach scope
        // from another company -- the WHERE CompanyId = @companyId guard in InsertScopeAsync.
        var result = await _repo.CreateUserAsync(
            _fixture.CompanyAId, "Quentin",
            new[] { "Cost Center Owner" },
            new[] { _fixture.X100Id }, Array.Empty<int>(), Array.Empty<int>());

        Assert.True(result.Success);

        var users = await _repo.GetUsersAsync(_fixture.CompanyAId);
        var created = Assert.Single(users, u => u.UserId == result.UserId);

        Assert.Empty(created.CostCenterIds);
    }

    [Fact]
    public async Task CreateUserAsync_DuplicateNameInCompany_ReturnsFriendlyError()
    {
        var result = await _repo.CreateUserAsync(
            _fixture.CompanyAId, "Alice", new[] { "Cost Center Owner" },
            Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>());

        Assert.False(result.Success);
        Assert.Contains("already exists", result.Error);
        Assert.Null(result.UserId);
    }

    [Fact]
    public async Task UpdateUserAsync_ReplacesNameRolesAndScope()
    {
        var created = await _repo.CreateUserAsync(
            _fixture.CompanyAId, "Rafael", new[] { "Cost Center Owner" },
            new[] { _fixture.Cc100Id }, Array.Empty<int>(), Array.Empty<int>());

        var updated = await _repo.UpdateUserAsync(
            created.UserId.Value, "Rafael Updated", new[] { "Service Owner" },
            Array.Empty<int>(), new[] { _fixture.Svc100Id }, Array.Empty<int>());

        Assert.True(updated.Success);

        var users = await _repo.GetUsersAsync(_fixture.CompanyAId);
        var row = Assert.Single(users, u => u.UserId == created.UserId);

        Assert.Equal("Rafael Updated", row.Name);
        Assert.Equal(new[] { "Service Owner" }, row.Roles);
        Assert.Empty(row.CostCenterIds);
        Assert.Equal(new[] { _fixture.Svc100Id }, row.ServiceIds);
    }

    [Fact]
    public async Task UpdateUserAsync_CrossCompanyScopeId_SilentlyRejected()
    {
        var created = await _repo.CreateUserAsync(
            _fixture.CompanyAId, "Sofia", new[] { "Cost Center Owner" },
            new[] { _fixture.Cc100Id }, Array.Empty<int>(), Array.Empty<int>());

        // X100 is Company B's cost center -- updating a Company A user with it must not attach.
        var updated = await _repo.UpdateUserAsync(
            created.UserId.Value, "Sofia", new[] { "Cost Center Owner" },
            new[] { _fixture.X100Id }, Array.Empty<int>(), Array.Empty<int>());

        Assert.True(updated.Success);

        var users = await _repo.GetUsersAsync(_fixture.CompanyAId);
        var row = Assert.Single(users, u => u.UserId == created.UserId);
        Assert.Empty(row.CostCenterIds);
    }

    [Fact]
    public async Task SetActiveAsync_DeactivatesThenReactivates()
    {
        var created = await _repo.CreateUserAsync(
            _fixture.CompanyAId, "Tariq", new[] { "Cost Center Owner" },
            Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>());

        await _repo.SetActiveAsync(created.UserId.Value, false);
        var afterDeactivate = await _repo.GetUsersAsync(_fixture.CompanyAId);
        Assert.False(Assert.Single(afterDeactivate, u => u.UserId == created.UserId).IsActive);

        await _repo.SetActiveAsync(created.UserId.Value, true);
        var afterReactivate = await _repo.GetUsersAsync(_fixture.CompanyAId);
        Assert.True(Assert.Single(afterReactivate, u => u.UserId == created.UserId).IsActive);
    }

    [Fact]
    public async Task GetReferenceDataAsync_ReturnsOnlyThatCompanysOptions()
    {
        var refData = await _repo.GetReferenceDataAsync(_fixture.CompanyAId);

        Assert.Contains(refData.CostCenters, c => c.CostCenterId == _fixture.Cc100Id);
        Assert.DoesNotContain(refData.CostCenters, c => c.CostCenterId == _fixture.X100Id);
        Assert.Contains(refData.Services, s => s.ServiceId == _fixture.Svc100Id);
        Assert.Contains(refData.BusinessUnits, b => b.BusinessUnitId == _fixture.Bu100Id);
    }

    [Fact]
    public async Task GetUserCompanyIdAsync_ReturnsCompanyForExistingUser_NullForUnknown()
    {
        Assert.Equal(_fixture.CompanyAId, await _repo.GetUserCompanyIdAsync(_fixture.AliceUserId));
        Assert.Null(await _repo.GetUserCompanyIdAsync(-1));
    }
}
}
