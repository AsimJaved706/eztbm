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

namespace EZTBM.Copilot.Web.Models
{

// DTOs mirroring AiService's admin controller/repository shapes exactly (field names match the
// records in src/EZTBM.Copilot.AiService/Data/UserAdminRepository.cs and
// Controllers/UserAdminController.cs), same convention as AiServiceDtos.cs.

public class AdminUserDto
{
    public int UserId { get; }
    public string Name { get; }
    public bool IsActive { get; }
    public string[] Roles { get; }
    public int[] CostCenterIds { get; }
    public int[] ServiceIds { get; }
    public int[] BusinessUnitIds { get; }

    public AdminUserDto(int UserId, string Name, bool IsActive, string[] Roles, int[] CostCenterIds, int[] ServiceIds, int[] BusinessUnitIds)
    {
        this.UserId = UserId;
        this.Name = Name;
        this.IsActive = IsActive;
        this.Roles = Roles;
        this.CostCenterIds = CostCenterIds;
        this.ServiceIds = ServiceIds;
        this.BusinessUnitIds = BusinessUnitIds;
    }
}

public class CostCenterOptionDto
{
    public int CostCenterId { get; }
    public string CostCenterNumber { get; }
    public string CostCenterName { get; }

    public CostCenterOptionDto(int CostCenterId, string CostCenterNumber, string CostCenterName)
    {
        this.CostCenterId = CostCenterId;
        this.CostCenterNumber = CostCenterNumber;
        this.CostCenterName = CostCenterName;
    }
}

public class ServiceOptionDto
{
    public int ServiceId { get; }
    public string ServiceCode { get; }
    public string ServiceName { get; }
    public int FiscalYear { get; }

    public ServiceOptionDto(int ServiceId, string ServiceCode, string ServiceName, int FiscalYear)
    {
        this.ServiceId = ServiceId;
        this.ServiceCode = ServiceCode;
        this.ServiceName = ServiceName;
        this.FiscalYear = FiscalYear;
    }
}

public class BusinessUnitOptionDto
{
    public int BusinessUnitId { get; }
    public string BuNumber { get; }
    public string BuName { get; }

    public BusinessUnitOptionDto(int BusinessUnitId, string BuNumber, string BuName)
    {
        this.BusinessUnitId = BusinessUnitId;
        this.BuNumber = BuNumber;
        this.BuName = BuName;
    }
}

public class ReferenceDataDto
{
    public IReadOnlyList<CostCenterOptionDto> CostCenters { get; }
    public IReadOnlyList<ServiceOptionDto> Services { get; }
    public IReadOnlyList<BusinessUnitOptionDto> BusinessUnits { get; }

    public ReferenceDataDto(IReadOnlyList<CostCenterOptionDto> CostCenters, IReadOnlyList<ServiceOptionDto> Services, IReadOnlyList<BusinessUnitOptionDto> BusinessUnits)
    {
        this.CostCenters = CostCenters;
        this.Services = Services;
        this.BusinessUnits = BusinessUnits;
    }
}

/// <summary>Body posted from the Create/Edit Users admin views (browser -> Web only; RequestingUserId comes from session server-side).</summary>
public class SaveUserRequestDto
{
    // Settable properties + a parameterless constructor are required here, not just a style
    // choice: this type is bound from posted FORM fields (Create/Edit actions take it as a plain
    // action parameter, no [FromBody]), and classic MVC's ComplexTypeModelBinder constructs
    // complex types via Activator.CreateInstance + property setters, not a matching constructor
    // the way [FromBody] JSON binding can. A get-only-property/constructor-only shape (what a
    // straight record-to-class conversion produces) throws "Could not create an instance" at
    // request time -- confirmed live in production after the .NET Core 2.0 migration.
    public string Name { get; set; }
    public string[] Roles { get; set; }
    public int[] CostCenterIds { get; set; }
    public int[] ServiceIds { get; set; }
    public int[] BusinessUnitIds { get; set; }

    public SaveUserRequestDto() { }

    public SaveUserRequestDto(string Name, string[] Roles, int[] CostCenterIds, int[] ServiceIds, int[] BusinessUnitIds)
    {
        this.Name = Name;
        this.Roles = Roles;
        this.CostCenterIds = CostCenterIds;
        this.ServiceIds = ServiceIds;
        this.BusinessUnitIds = BusinessUnitIds;
    }
}

// Settings/Usage DTOs (Settings/Usage plan section 3) -- same convention: hand-mirrored PascalCase
// records matching AiService's SettingsController/UsageController response shapes exactly.

/// <summary>Matches AiService's SettingsController.SettingsResponse exactly.</summary>
public class SettingsDto
{
    public bool HasApiKey { get; }
    public string MaskedApiKey { get; }
    public string Model { get; }

    public SettingsDto(bool HasApiKey, string MaskedApiKey, string Model)
    {
        this.HasApiKey = HasApiKey;
        this.MaskedApiKey = MaskedApiKey;
        this.Model = Model;
    }
}

/// <summary>Body posted from Views/Settings/Index.cshtml (browser -> Web only; RequestingUserId comes from session server-side). Blank ApiKey/Model leaves that field unchanged on the server.</summary>
public class SaveSettingsRequestDto
{
    // Same reason as SaveUserRequestDto above: bound from a posted FORM, needs a parameterless
    // constructor + settable properties for classic MVC's ComplexTypeModelBinder.
    public string ApiKey { get; set; }
    public string Model { get; set; }

    public SaveSettingsRequestDto() { }

    public SaveSettingsRequestDto(string ApiKey, string Model)
    {
        this.ApiKey = ApiKey;
        this.Model = Model;
    }
}

public class UsageSummaryDto
{
    public int AiCalls { get; }
    public long TotalTokens { get; }
    public decimal TotalCostUsd { get; }

    public UsageSummaryDto(int AiCalls, long TotalTokens, decimal TotalCostUsd)
    {
        this.AiCalls = AiCalls;
        this.TotalTokens = TotalTokens;
        this.TotalCostUsd = TotalCostUsd;
    }
}

public class UsageByUserDto
{
    public int UserId { get; }
    public string UserName { get; }
    public int AiCalls { get; }
    public long TotalTokens { get; }
    public decimal TotalCostUsd { get; }

    public UsageByUserDto(int UserId, string UserName, int AiCalls, long TotalTokens, decimal TotalCostUsd)
    {
        this.UserId = UserId;
        this.UserName = UserName;
        this.AiCalls = AiCalls;
        this.TotalTokens = TotalTokens;
        this.TotalCostUsd = TotalCostUsd;
    }
}

public class UsageByDayDto
{
    public DateTime Day { get; }
    public int AiCalls { get; }
    public long TotalTokens { get; }
    public decimal TotalCostUsd { get; }

    public UsageByDayDto(DateTime Day, int AiCalls, long TotalTokens, decimal TotalCostUsd)
    {
        this.Day = Day;
        this.AiCalls = AiCalls;
        this.TotalTokens = TotalTokens;
        this.TotalCostUsd = TotalCostUsd;
    }
}

/// <summary>Matches AiService's UsageController.UsageReport exactly.</summary>
public class UsageReportDto
{
    public UsageSummaryDto Summary { get; }
    public IReadOnlyList<UsageByUserDto> ByUser { get; }
    public IReadOnlyList<UsageByDayDto> ByDay { get; }

    public UsageReportDto(UsageSummaryDto Summary, IReadOnlyList<UsageByUserDto> ByUser, IReadOnlyList<UsageByDayDto> ByDay)
    {
        this.Summary = Summary;
        this.ByUser = ByUser;
        this.ByDay = ByDay;
    }
}
}
