using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

using EZTBM.Copilot.AiService.Access;

namespace EZTBM.Copilot.AiService.Tests
{

public class UserScopeLoaderTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly UserScopeLoader _loader;

    public UserScopeLoaderTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        _loader = new UserScopeLoader(TestHelpers.ConnectionFactory(fixture));
    }

    [Fact]
    public async Task LoadAsync_SingleRoleUser_ReturnsOwnScopeOnly()
    {
        var scope = await _loader.LoadAsync(_fixture.AliceUserId);

        Assert.Equal(_fixture.CompanyAId, scope.CompanyId);
        Assert.Equal(new[] { "Cost Center Owner" }, scope.Roles);
        Assert.Equal(new[] { _fixture.Cc100Id }, scope.ScopedCostCenterIds);
        Assert.Empty(scope.ScopedServiceIds);
        Assert.Empty(scope.ScopedBusinessUnitIds);
    }

    [Fact]
    public async Task LoadAsync_MultiRoleUser_ReturnsCombinedAccessAcrossRoles()
    {
        var scope = await _loader.LoadAsync(_fixture.MoUserId);

        Assert.Contains("Cost Center Owner", scope.Roles);
        Assert.Contains("Service Owner", scope.Roles);
        Assert.Equal(2, scope.Roles.Length);
        Assert.Equal(new[] { _fixture.Cc200Id }, scope.ScopedCostCenterIds);
        Assert.Equal(new[] { _fixture.Svc100Id }, scope.ScopedServiceIds);
    }

    [Fact]
    public async Task LoadAsync_BusinessUnitOwnerOnlyUser_HasEmptyCostCenterAndServiceScope()
    {
        // Structurally proves "no Actuals access" for BU-Owner-only users: both the cost-center
        // and service scope collections used for Actuals filtering are empty.
        var scope = await _loader.LoadAsync(_fixture.BethUserId);

        Assert.Equal(new[] { "Business Unit Owner" }, scope.Roles);
        Assert.Empty(scope.ScopedCostCenterIds);
        Assert.Empty(scope.ScopedServiceIds);
        Assert.Equal(new[] { _fixture.Bu100Id }, scope.ScopedBusinessUnitIds);
    }

    [Fact]
    public async Task LoadAsync_CioUser_HasNoExplicitScopeRowsButCioRole()
    {
        var scope = await _loader.LoadAsync(_fixture.CioUserId);

        Assert.Equal(new[] { "CIO" }, scope.Roles);
        Assert.Empty(scope.ScopedCostCenterIds);
        Assert.Empty(scope.ScopedServiceIds);
    }

    [Fact]
    public async Task LoadAsync_UnknownUser_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _loader.LoadAsync(-1));
    }

    [Fact]
    public async Task ToToolContext_ProjectsCompanyRolesAndCostCenterAndServiceScopeOnly()
    {
        var scope = await _loader.LoadAsync(_fixture.MoUserId);
        var ctx = scope.ToToolContext();

        Assert.Equal(scope.CompanyId, ctx.CompanyId);
        Assert.Equal(scope.UserId, ctx.UserId);
        Assert.Equal(scope.Roles, ctx.Roles);
        Assert.Equal(scope.ScopedCostCenterIds, ctx.ScopedCostCenterIds);
        Assert.Equal(scope.ScopedServiceIds, ctx.ScopedServiceIds);
    }

    [Fact]
    public async Task IsAdmin_CioUser_IsTrue()
    {
        var scope = await _loader.LoadAsync(_fixture.CioUserId);
        Assert.True(scope.IsAdmin);
    }

    [Fact]
    public async Task IsAdmin_CostCenterOwnerOnlyUser_IsFalse()
    {
        var scope = await _loader.LoadAsync(_fixture.AliceUserId);
        Assert.False(scope.IsAdmin);
    }

    [Fact]
    public async Task IsAdmin_BusinessUnitOwnerOnlyUser_IsFalse()
    {
        var scope = await _loader.LoadAsync(_fixture.BethUserId);
        Assert.False(scope.IsAdmin);
    }

    [Fact]
    public async Task IsAdmin_MultiRoleUserIncludingCio_IsTrue()
    {
        // Mo is Cost Center Owner + Service Owner only in the fixture; prove a role set that
        // additionally includes CIO (built in-memory, not loaded) satisfies IsAdmin too.
        var scope = await _loader.LoadAsync(_fixture.MoUserId);
        var withCio = new UserScope(
            scope.UserId, scope.UserName, scope.CompanyId, scope.CompanyName,
            scope.Roles.Append("CIO").ToArray(), scope.ScopedCostCenterIds, scope.ScopedServiceIds, scope.ScopedBusinessUnitIds);
        Assert.True(withCio.IsAdmin);
        Assert.False(scope.IsAdmin);
    }

    [Fact]
    public async Task IsAdmin_TbmAdminRole_IsTrue()
    {
        var scope = await _loader.LoadAsync(_fixture.CioUserId);
        var asTbmAdmin = new UserScope(
            scope.UserId, scope.UserName, scope.CompanyId, scope.CompanyName,
            new[] { "TBM Admin" }, scope.ScopedCostCenterIds, scope.ScopedServiceIds, scope.ScopedBusinessUnitIds);
        Assert.True(asTbmAdmin.IsAdmin);
    }
}
}
