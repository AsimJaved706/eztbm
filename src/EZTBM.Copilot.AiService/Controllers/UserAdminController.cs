using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Data;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.AiService.Controllers
{

public class CreateUserRequest
{
    public int RequestingUserId { get; }
    public int CompanyId { get; }
    public string Name { get; }
    public string[] Roles { get; }
    public int[] CostCenterIds { get; }
    public int[] ServiceIds { get; }
    public int[] BusinessUnitIds { get; }

    public CreateUserRequest(int RequestingUserId, int CompanyId, string Name, string[] Roles, int[] CostCenterIds, int[] ServiceIds, int[] BusinessUnitIds)
    {
        this.RequestingUserId = RequestingUserId;
        this.CompanyId = CompanyId;
        this.Name = Name;
        this.Roles = Roles;
        this.CostCenterIds = CostCenterIds;
        this.ServiceIds = ServiceIds;
        this.BusinessUnitIds = BusinessUnitIds;
    }
}

public class UpdateUserRequest
{
    public int RequestingUserId { get; }
    public string Name { get; }
    public string[] Roles { get; }
    public int[] CostCenterIds { get; }
    public int[] ServiceIds { get; }
    public int[] BusinessUnitIds { get; }

    public UpdateUserRequest(int RequestingUserId, string Name, string[] Roles, int[] CostCenterIds, int[] ServiceIds, int[] BusinessUnitIds)
    {
        this.RequestingUserId = RequestingUserId;
        this.Name = Name;
        this.Roles = Roles;
        this.CostCenterIds = CostCenterIds;
        this.ServiceIds = ServiceIds;
        this.BusinessUnitIds = BusinessUnitIds;
    }
}

public class SetActiveRequest
{
    public int RequestingUserId { get; }
    public bool IsActive { get; }

    public SetActiveRequest(int RequestingUserId, bool IsActive)
    {
        this.RequestingUserId = RequestingUserId;
        this.IsActive = IsActive;
    }
}

/// <summary>
/// Users admin screen (plan section 2) -- CIO/TBM Admin only, own company only. Every action
/// re-derives the requester's scope from the database via UserScopeLoader and throws
/// UnauthorizedAccessException (-&gt; 403, same pattern ChatController already uses) when the
/// requester isn't an admin, or isn't acting on their own company.
/// </summary>
[Route("api/admin")]
public class UserAdminController : ControllerBase
{
    private static readonly string[] KnownRoles =
        { "Cost Center Owner", "Service Owner", "Business Unit Owner", "CIO", "TBM Admin" };

    private readonly UserAdminRepository _repo;
    private readonly UserScopeLoader _scopeLoader;

    public UserAdminController(UserAdminRepository repo, UserScopeLoader scopeLoader)
    {
        _repo = repo;
        _scopeLoader = scopeLoader;
    }

    [HttpGet("users")]
    public async Task<IActionResult> GetUsers(
        [FromQuery] int companyId, [FromQuery] int requestingUserId, CancellationToken ct)
    {
        try
        {
            var scope = await RequireAdminForCompanyAsync(requestingUserId, companyId);
            return Ok(await _repo.GetUsersAsync(companyId, ct));
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }

    [HttpGet("reference-data")]
    public async Task<IActionResult> GetReferenceData(
        [FromQuery] int companyId, [FromQuery] int requestingUserId, CancellationToken ct)
    {
        try
        {
            await RequireAdminForCompanyAsync(requestingUserId, companyId);
            return Ok(await _repo.GetReferenceDataAsync(companyId, ct));
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }

    [HttpPost("users")]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request, CancellationToken ct)
    {
        var validationError = Validate(request.Name, request.Roles);
        if (validationError != null) return BadRequest(validationError);

        try
        {
            await RequireAdminForCompanyAsync(request.RequestingUserId, request.CompanyId);

            var result = await _repo.CreateUserAsync(
                request.CompanyId, request.Name.Trim(), request.Roles,
                request.CostCenterIds, request.ServiceIds, request.BusinessUnitIds, ct);

            if (!result.Success) return BadRequest(result.Error);
            return Ok(new { userId = result.UserId });
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }

    [HttpPut("users/{id:int}")]
    public async Task<IActionResult> UpdateUser(int id, [FromBody] UpdateUserRequest request, CancellationToken ct)
    {
        var validationError = Validate(request.Name, request.Roles);
        if (validationError != null) return BadRequest(validationError);

        try
        {
            var scope = await _scopeLoader.LoadAsync(request.RequestingUserId);
            if (!scope.IsAdmin) throw new UnauthorizedAccessException();

            var targetCompanyId = await _repo.GetUserCompanyIdAsync(id, ct);
            if (targetCompanyId is null) return NotFound($"User {id} not found.");
            if (targetCompanyId != scope.CompanyId) throw new UnauthorizedAccessException();

            var result = await _repo.UpdateUserAsync(
                id, request.Name.Trim(), request.Roles,
                request.CostCenterIds, request.ServiceIds, request.BusinessUnitIds, ct);

            if (!result.Success) return BadRequest(result.Error);
            return Ok(new { userId = id });
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }

    [HttpPost("users/{id:int}/active")]
    public async Task<IActionResult> SetActive(int id, [FromBody] SetActiveRequest request, CancellationToken ct)
    {
        try
        {
            var scope = await _scopeLoader.LoadAsync(request.RequestingUserId);
            if (!scope.IsAdmin) throw new UnauthorizedAccessException();

            var targetCompanyId = await _repo.GetUserCompanyIdAsync(id, ct);
            if (targetCompanyId is null) return NotFound($"User {id} not found.");
            if (targetCompanyId != scope.CompanyId) throw new UnauthorizedAccessException();

            await _repo.SetActiveAsync(id, request.IsActive, ct);
            return Ok();
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }

    private async Task<UserScope> RequireAdminForCompanyAsync(int requestingUserId, int companyId)
    {
        var scope = await _scopeLoader.LoadAsync(requestingUserId);
        if (!scope.IsAdmin || scope.CompanyId != companyId) throw new UnauthorizedAccessException();
        return scope;
    }

    private static string Validate(string name, string[] roles)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Name is required.";
        if (roles.Length == 0) return "At least one role is required.";
        var unknown = roles.Except(KnownRoles).ToArray();
        if (unknown.Length > 0) return $"Unknown role(s): {string.Join(", ", unknown)}.";
        return null;
    }
}
}
