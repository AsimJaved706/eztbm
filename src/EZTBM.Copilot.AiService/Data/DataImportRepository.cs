using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using System.Data;
using System.Data.SqlClient;
using Dapper;
using ClosedXML.Excel;
using EZTBM.Copilot.ImportShared;

namespace EZTBM.Copilot.AiService.Data
{

public class ImportError
{
    public string Sheet { get; }
    public int Row { get; }
    public string Message { get; }

    public ImportError(string Sheet, int Row, string Message)
    {
        this.Sheet = Sheet;
        this.Row = Row;
        this.Message = Message;
    }
}

public class ImportTableResult
{
    public int Inserted { get; set; }
    public int Updated { get; set; }
}

public class ImportResult
{
    public bool Success { get; }
    public IReadOnlyDictionary<string, ImportTableResult> Tables { get; }
    public IReadOnlyList<ImportError> Errors { get; }

    private ImportResult(bool success, IReadOnlyDictionary<string, ImportTableResult> tables, IReadOnlyList<ImportError> errors)
    {
        Success = success;
        Tables = tables;
        Errors = errors;
    }

    public static ImportResult Failed(IReadOnlyList<ImportError> errors) =>
        new ImportResult(false, new Dictionary<string, ImportTableResult>(), errors);

    public static ImportResult Ok(IReadOnlyDictionary<string, ImportTableResult> tables) =>
        new ImportResult(true, tables, Array.Empty<ImportError>());
}

/// <summary>
/// Backs the super-admin "Import Data" screen: an append/update (not full-reload) counterpart to
/// the one-time EZTBM.Copilot.DataImport console tool. Each of the 8 known sheets is optional --
/// a workbook containing only e.g. a revised Budget sheet is valid. Validation (required fields
/// per row) runs fully before any database write (all-or-nothing): if any row anywhere is
/// invalid, nothing is written and every error is reported together.
///
/// Master/reference tables (Companies/Users/CostCenters/Accounts/Vendors/ServiceCatalog/
/// BusinessUnits/UserRoles/scope junctions) are upserted by natural key using the same
/// UPDATE-then-INSERT-if-zero-rows pattern as AppSettingsRepository.SetAsync, and existing rows
/// not mentioned in this upload are left untouched (no delete-all, unlike the console tool).
/// Actuals has no natural key and is always appended. Budget is upserted by its natural grain
/// (CompanyId, FiscalYear, AccountNumber, CostCenterNumber, VendorNumber, ContractNumber) so a
/// revised Budget upload can update existing monthly figures.
/// </summary>
public class DataImportRepository
{
    private readonly IDbConnectionFactory _factory;

    public DataImportRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<ImportResult> ImportAsync(XLWorkbook wb, CancellationToken ct = default)
    {
        var errors = new List<ImportError>();

        List<CostCenterRow> ccRows = null;
        List<AccountRow> acctRows = null;
        List<VendorRow> vendorRows = null;
        List<ServiceCatalogRow> svcRows = null;
        List<BusinessUnitRow> buRows = null;
        List<ImportShared.UserRow> userRows = null;
        List<ActualsRow> actualsRows = null;
        List<BudgetRow> budgetRows = null;

        if (wb.TryGetSheet("Cost Centers", out var ccWs))
        {
            ccRows = Readers.ReadCostCenters(ccWs);
            foreach (var r in ccRows)
            {
                if (string.IsNullOrWhiteSpace(r.CcNumber)) errors.Add(new ImportError("Cost Centers", r.RowNumber, "Cost Center Number is required."));
                if (string.IsNullOrWhiteSpace(r.CcName)) errors.Add(new ImportError("Cost Centers", r.RowNumber, "Cost Center Name is required."));
            }
        }

        if (wb.TryGetSheet("Accounts", out var acctWs))
        {
            acctRows = Readers.ReadAccounts(acctWs);
            foreach (var r in acctRows)
            {
                if (string.IsNullOrWhiteSpace(r.AccountNumber)) errors.Add(new ImportError("Accounts", r.RowNumber, "Account Number is required."));
                if (string.IsNullOrWhiteSpace(r.AccountDescription)) errors.Add(new ImportError("Accounts", r.RowNumber, "Account Description is required."));
            }
        }

        if (wb.TryGetSheet("Vendors", out var vendorWs))
        {
            vendorRows = Readers.ReadVendors(vendorWs);
            foreach (var r in vendorRows)
            {
                if (string.IsNullOrWhiteSpace(r.VendorNumber)) errors.Add(new ImportError("Vendors", r.RowNumber, "Vendor Number is required."));
                if (string.IsNullOrWhiteSpace(r.VendorName)) errors.Add(new ImportError("Vendors", r.RowNumber, "Vendor Name is required."));
            }
        }

        if (wb.TryGetSheet("Service Catalog", out var svcWs))
        {
            svcRows = Readers.ReadServiceCatalog(svcWs);
            foreach (var r in svcRows)
            {
                if (string.IsNullOrWhiteSpace(r.ServiceCode)) errors.Add(new ImportError("Service Catalog", r.RowNumber, "Service Code is required."));
                if (string.IsNullOrWhiteSpace(r.ServiceName)) errors.Add(new ImportError("Service Catalog", r.RowNumber, "Services (name) is required."));
                if (r.FiscalYear <= 0) errors.Add(new ImportError("Service Catalog", r.RowNumber, "Fiscal Year is required."));
            }
        }

        if (wb.TryGetSheet("Business Units", out var buWs))
        {
            buRows = Readers.ReadBusinessUnits(buWs);
            foreach (var r in buRows)
            {
                if (string.IsNullOrWhiteSpace(r.BuNumber)) errors.Add(new ImportError("Business Units", r.RowNumber, "BU Number is required."));
                if (string.IsNullOrWhiteSpace(r.BuName)) errors.Add(new ImportError("Business Units", r.RowNumber, "BU Name is required."));
            }
        }

        if (wb.TryGetSheet("Users", out var userWs))
        {
            userRows = Readers.ReadUsers(userWs);
            foreach (var r in userRows)
            {
                if (string.IsNullOrWhiteSpace(r.Name)) errors.Add(new ImportError("Users", r.RowNumber, "User is required."));
                if (string.IsNullOrWhiteSpace(r.Role)) errors.Add(new ImportError("Users", r.RowNumber, "Role is required."));
            }
        }

        if (wb.TryGetSheet("Actuals", out var actualsWs))
        {
            actualsRows = Readers.ReadActuals(actualsWs);
            foreach (var r in actualsRows)
            {
                if (string.IsNullOrWhiteSpace(r.AccountNumber)) errors.Add(new ImportError("Actuals", r.RowNumber, "Account Number is required."));
                if (string.IsNullOrWhiteSpace(r.CostCenterNumber)) errors.Add(new ImportError("Actuals", r.RowNumber, "Cost Center Number is required."));
                if (string.IsNullOrWhiteSpace(r.AccountingPeriod)) errors.Add(new ImportError("Actuals", r.RowNumber, "Accounting Period is required."));
                if (r.FiscalYear <= 0) errors.Add(new ImportError("Actuals", r.RowNumber, "Fiscal Year is required."));
                if (!r.AmountUsd.HasValue) errors.Add(new ImportError("Actuals", r.RowNumber, "Amount (USD) is required and must be numeric."));
            }
        }

        if (wb.TryGetSheet("Budget", out var budgetWs))
        {
            budgetRows = Readers.ReadBudget(budgetWs);
            foreach (var r in budgetRows)
            {
                if (string.IsNullOrWhiteSpace(r.AccountNumber)) errors.Add(new ImportError("Budget", r.RowNumber, "Account Number is required."));
                if (string.IsNullOrWhiteSpace(r.CostCenterNumber)) errors.Add(new ImportError("Budget", r.RowNumber, "Cost Center Number is required."));
                if (r.FiscalYear <= 0) errors.Add(new ImportError("Budget", r.RowNumber, "Fiscal Year is required."));
            }
        }

        if (errors.Count > 0)
            return ImportResult.Failed(errors);

        var tables = new Dictionary<string, ImportTableResult>
        {
            ["Companies"] = new ImportTableResult(),
            ["Users"] = new ImportTableResult(),
            ["UserRoles"] = new ImportTableResult(),
            ["CostCenters"] = new ImportTableResult(),
            ["Accounts"] = new ImportTableResult(),
            ["Vendors"] = new ImportTableResult(),
            ["ServiceCatalog"] = new ImportTableResult(),
            ["BusinessUnits"] = new ImportTableResult(),
            ["ScopeJunctions"] = new ImportTableResult(),
            ["Actuals"] = new ImportTableResult(),
            ["Budget"] = new ImportTableResult(),
        };

        using (var conn = (SqlConnection)_factory.Create())
        {
            conn.Open();
            using (var tx = conn.BeginTransaction())
            {
                var companyIdByCode = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                async Task<int> ResolveCompanyAsync(string code)
                {
                    if (companyIdByCode.TryGetValue(code, out var existing)) return existing;

                    var id = await conn.QuerySingleOrDefaultAsync<int?>(
                        "SELECT CompanyId FROM Companies WHERE Code = @code", new { code }, tx);
                    if (!id.HasValue)
                    {
                        id = await conn.ExecuteScalarAsync<int>(
                            "INSERT INTO Companies (Code, Name, Kind) OUTPUT INSERTED.CompanyId VALUES (@code, @code, NULL)",
                            new { code }, tx);
                        tables["Companies"].Inserted++;
                    }
                    companyIdByCode[code] = id.Value;
                    return id.Value;
                }

                // ---- Users + UserRoles ----
                if (userRows != null)
                {
                    foreach (var (companyCode, name) in userRows.Select(u => (u.Customer, u.Name)).Distinct())
                    {
                        var companyId = await ResolveCompanyAsync(companyCode);
                        var userId = await conn.QuerySingleOrDefaultAsync<int?>(
                            "SELECT UserId FROM Users WHERE CompanyId = @companyId AND Name = @name", new { companyId, name }, tx);
                        if (!userId.HasValue)
                        {
                            await conn.ExecuteAsync(
                                "INSERT INTO Users (CompanyId, Name, IsActive) VALUES (@companyId, @name, 1)",
                                new { companyId, name }, tx);
                            tables["Users"].Inserted++;
                        }
                    }

                    foreach (var u in userRows)
                    {
                        var companyId = await ResolveCompanyAsync(u.Customer);
                        var userId = await conn.QuerySingleAsync<int>(
                            "SELECT UserId FROM Users WHERE CompanyId = @companyId AND Name = @name", new { companyId, name = u.Name }, tx);
                        var exists = await conn.ExecuteScalarAsync<int>(
                            "SELECT COUNT(1) FROM UserRoles WHERE UserId = @userId AND Role = @role", new { userId, role = u.Role }, tx);
                        if (exists == 0)
                        {
                            await conn.ExecuteAsync(
                                "INSERT INTO UserRoles (UserId, Role) VALUES (@userId, @role)", new { userId, role = u.Role }, tx);
                            tables["UserRoles"].Inserted++;
                        }
                    }
                }

                // ---- CostCenters / Accounts / Vendors / ServiceCatalog / BusinessUnits ----
                if (ccRows != null)
                {
                    foreach (var r in ccRows)
                    {
                        var companyId = await ResolveCompanyAsync(r.Customer);
                        var updated = await conn.ExecuteAsync(
                            @"UPDATE CostCenters SET CostCenterName = @ccName, CcOwnerName = @ccOwner
                              WHERE CompanyId = @companyId AND CostCenterNumber = @ccNumber",
                            new { companyId, ccNumber = r.CcNumber, ccName = r.CcName, ccOwner = r.CcOwner }, tx);
                        if (updated == 0)
                        {
                            await conn.ExecuteAsync(
                                @"INSERT INTO CostCenters (CompanyId, CostCenterNumber, CostCenterName, CcOwnerName)
                                  VALUES (@companyId, @ccNumber, @ccName, @ccOwner)",
                                new { companyId, ccNumber = r.CcNumber, ccName = r.CcName, ccOwner = r.CcOwner }, tx);
                            tables["CostCenters"].Inserted++;
                        }
                        else tables["CostCenters"].Updated++;
                    }
                }

                if (acctRows != null)
                {
                    foreach (var r in acctRows)
                    {
                        var companyId = await ResolveCompanyAsync(r.Customer);
                        var updated = await conn.ExecuteAsync(
                            @"UPDATE Accounts SET AccountDescription = @description, Type = @type, FinanceCategory = @category
                              WHERE CompanyId = @companyId AND AccountNumber = @accountNumber",
                            new { companyId, accountNumber = r.AccountNumber, description = r.AccountDescription, type = r.Type, category = r.FinanceCategory }, tx);
                        if (updated == 0)
                        {
                            await conn.ExecuteAsync(
                                @"INSERT INTO Accounts (CompanyId, AccountNumber, AccountDescription, Type, FinanceCategory)
                                  VALUES (@companyId, @accountNumber, @description, @type, @category)",
                                new { companyId, accountNumber = r.AccountNumber, description = r.AccountDescription, type = r.Type, category = r.FinanceCategory }, tx);
                            tables["Accounts"].Inserted++;
                        }
                        else tables["Accounts"].Updated++;
                    }
                }

                if (vendorRows != null)
                {
                    foreach (var r in vendorRows.GroupBy(v => v.VendorNumber).Select(g => g.First()))
                    {
                        var updated = await conn.ExecuteAsync(
                            "UPDATE Vendors SET VendorName = @vendorName WHERE VendorNumber = @vendorNumber",
                            new { vendorNumber = r.VendorNumber, vendorName = r.VendorName }, tx);
                        if (updated == 0)
                        {
                            await conn.ExecuteAsync(
                                "INSERT INTO Vendors (VendorNumber, VendorName) VALUES (@vendorNumber, @vendorName)",
                                new { vendorNumber = r.VendorNumber, vendorName = r.VendorName }, tx);
                            tables["Vendors"].Inserted++;
                        }
                        else tables["Vendors"].Updated++;
                    }
                }

                if (svcRows != null)
                {
                    foreach (var r in svcRows)
                    {
                        var companyId = await ResolveCompanyAsync(r.Customer);
                        var updated = await conn.ExecuteAsync(
                            @"UPDATE ServiceCatalog
                              SET CostCenterNumber = @ccNumber, CostCenterName = @ccName, ServiceName = @serviceName,
                                  ServiceOwnerName = @owner, ConsumptionUnit = @unit, ServiceCategory = @category,
                                  DirectCost = @directCost, LaborCost = @laborCost, TotalInitialCost = @totalCost
                              WHERE CompanyId = @companyId AND ServiceCode = @serviceCode AND FiscalYear = @fiscalYear",
                            new
                            {
                                companyId, serviceCode = r.ServiceCode, fiscalYear = r.FiscalYear, ccNumber = r.CcNumber, ccName = r.CcName,
                                serviceName = r.ServiceName, owner = r.ServiceOwner, unit = r.ConsumptionUnit, category = r.ServiceCategory,
                                directCost = r.DirectCost, laborCost = r.LaborCost, totalCost = r.TotalInitialCost
                            }, tx);
                        if (updated == 0)
                        {
                            await conn.ExecuteAsync(
                                @"INSERT INTO ServiceCatalog
                                    (CompanyId, CostCenterNumber, CostCenterName, ServiceName, ServiceOwnerName, ConsumptionUnit,
                                     ServiceCategory, ServiceCode, FiscalYear, DirectCost, LaborCost, TotalInitialCost)
                                  VALUES
                                    (@companyId, @ccNumber, @ccName, @serviceName, @owner, @unit,
                                     @category, @serviceCode, @fiscalYear, @directCost, @laborCost, @totalCost)",
                                new
                                {
                                    companyId, ccNumber = r.CcNumber, ccName = r.CcName, serviceName = r.ServiceName, owner = r.ServiceOwner,
                                    unit = r.ConsumptionUnit, category = r.ServiceCategory, serviceCode = r.ServiceCode, fiscalYear = r.FiscalYear,
                                    directCost = r.DirectCost, laborCost = r.LaborCost, totalCost = r.TotalInitialCost
                                }, tx);
                            tables["ServiceCatalog"].Inserted++;
                        }
                        else tables["ServiceCatalog"].Updated++;
                    }
                }

                if (buRows != null)
                {
                    foreach (var r in buRows)
                    {
                        var companyId = await ResolveCompanyAsync(r.Customer);
                        var updated = await conn.ExecuteAsync(
                            @"UPDATE BusinessUnits SET BuName = @buName, BuOwnerName = @buOwner
                              WHERE CompanyId = @companyId AND BuNumber = @buNumber",
                            new { companyId, buNumber = r.BuNumber, buName = r.BuName, buOwner = r.BuOwner }, tx);
                        if (updated == 0)
                        {
                            await conn.ExecuteAsync(
                                @"INSERT INTO BusinessUnits (CompanyId, BuNumber, BuName, BuOwnerName)
                                  VALUES (@companyId, @buNumber, @buName, @buOwner)",
                                new { companyId, buNumber = r.BuNumber, buName = r.BuName, buOwner = r.BuOwner }, tx);
                            tables["BusinessUnits"].Inserted++;
                        }
                        else tables["BusinessUnits"].Updated++;
                    }
                }

                // ---- Scope junctions (owner-name matching, additive only) ----
                if (ccRows != null || svcRows != null || buRows != null)
                {
                    var usersByName = (await conn.QueryAsync<(int UserId, int CompanyId, string Name)>(
                        "SELECT UserId, CompanyId, Name FROM Users", transaction: tx))
                        .ToDictionary(u => (u.CompanyId, u.Name.Trim().ToLowerInvariant()), u => u.UserId);

                    bool TryResolveOwner(int companyId, string ownerName, out int userId)
                    {
                        userId = 0;
                        if (string.IsNullOrWhiteSpace(ownerName)) return false;
                        return usersByName.TryGetValue((companyId, ownerName.Trim().ToLowerInvariant()), out userId);
                    }

                    if (ccRows != null)
                    {
                        var costCenterIdByKey = (await conn.QueryAsync<(int CostCenterId, int CompanyId, string CostCenterNumber)>(
                            "SELECT CostCenterId, CompanyId, CostCenterNumber FROM CostCenters", transaction: tx))
                            .ToDictionary(c => (c.CompanyId, c.CostCenterNumber), c => c.CostCenterId);
                        foreach (var r in ccRows)
                        {
                            var companyId = companyIdByCode[r.Customer];
                            if (!costCenterIdByKey.TryGetValue((companyId, r.CcNumber), out var costCenterId)) continue;
                            if (!TryResolveOwner(companyId, r.CcOwner, out var userId)) continue;
                            var inserted = await conn.ExecuteAsync(
                                @"INSERT INTO UserCostCenterScope (UserId, CostCenterId)
                                  SELECT @userId, @costCenterId
                                  WHERE NOT EXISTS (SELECT 1 FROM UserCostCenterScope WHERE UserId = @userId AND CostCenterId = @costCenterId)",
                                new { userId, costCenterId }, tx);
                            tables["ScopeJunctions"].Inserted += inserted;
                        }
                    }

                    if (svcRows != null)
                    {
                        var serviceIdByKey = (await conn.QueryAsync<(int ServiceId, int CompanyId, string ServiceCode, int FiscalYear)>(
                            "SELECT ServiceId, CompanyId, ServiceCode, FiscalYear FROM ServiceCatalog", transaction: tx))
                            .ToDictionary(s => (s.CompanyId, s.ServiceCode, s.FiscalYear), s => s.ServiceId);
                        foreach (var r in svcRows)
                        {
                            var companyId = companyIdByCode[r.Customer];
                            if (!serviceIdByKey.TryGetValue((companyId, r.ServiceCode, r.FiscalYear), out var serviceId)) continue;
                            if (!TryResolveOwner(companyId, r.ServiceOwner, out var userId)) continue;
                            var inserted = await conn.ExecuteAsync(
                                @"INSERT INTO UserServiceScope (UserId, ServiceId)
                                  SELECT @userId, @serviceId
                                  WHERE NOT EXISTS (SELECT 1 FROM UserServiceScope WHERE UserId = @userId AND ServiceId = @serviceId)",
                                new { userId, serviceId }, tx);
                            tables["ScopeJunctions"].Inserted += inserted;
                        }
                    }

                    if (buRows != null)
                    {
                        var buIdByKey = (await conn.QueryAsync<(int BusinessUnitId, int CompanyId, string BuNumber)>(
                            "SELECT BusinessUnitId, CompanyId, BuNumber FROM BusinessUnits", transaction: tx))
                            .ToDictionary(b => (b.CompanyId, b.BuNumber), b => b.BusinessUnitId);
                        foreach (var r in buRows)
                        {
                            var companyId = companyIdByCode[r.Customer];
                            if (!buIdByKey.TryGetValue((companyId, r.BuNumber), out var businessUnitId)) continue;
                            if (!TryResolveOwner(companyId, r.BuOwner, out var userId)) continue;
                            var inserted = await conn.ExecuteAsync(
                                @"INSERT INTO UserBusinessUnitScope (UserId, BusinessUnitId)
                                  SELECT @userId, @businessUnitId
                                  WHERE NOT EXISTS (SELECT 1 FROM UserBusinessUnitScope WHERE UserId = @userId AND BusinessUnitId = @businessUnitId)",
                                new { userId, businessUnitId }, tx);
                            tables["ScopeJunctions"].Inserted += inserted;
                        }
                    }
                }

                // ---- Actuals (always append; soft FK resolution, same as the console tool) ----
                if (actualsRows != null)
                {
                    foreach (var r in actualsRows)
                    {
                        var companyId = await ResolveCompanyAsync(r.Customer);
                        var accountId = await conn.QuerySingleOrDefaultAsync<int?>(
                            "SELECT AccountId FROM Accounts WHERE CompanyId = @companyId AND AccountNumber = @accountNumber",
                            new { companyId, accountNumber = r.AccountNumber }, tx);
                        var vendorId = r.VendorNumber == null ? null : await conn.QuerySingleOrDefaultAsync<int?>(
                            "SELECT VendorId FROM Vendors WHERE VendorNumber = @vendorNumber", new { vendorNumber = r.VendorNumber }, tx);
                        var costCenterId = await conn.QuerySingleOrDefaultAsync<int?>(
                            "SELECT CostCenterId FROM CostCenters WHERE CompanyId = @companyId AND CostCenterNumber = @costCenterNumber",
                            new { companyId, costCenterNumber = r.CostCenterNumber }, tx);

                        await conn.ExecuteAsync(
                            @"INSERT INTO Actuals
                                (CompanyId, AccountId, AccountNumber, ExpenseDescription, VendorId, VendorNumber, VendorName,
                                 AmountUsd, AccountDescription, SpendCategory, CostCenterId, CostCenterNumber, CostCenterName,
                                 CcOwnerName, AccountingPeriod, FiscalYear, ContractNumber, ServiceCode, AllocatedService, ServiceMappingStatus)
                              VALUES
                                (@companyId, @accountId, @accountNumber, @expenseDescription, @vendorId, @vendorNumber, @vendorName,
                                 @amountUsd, @accountDescription, @spendCategory, @costCenterId, @costCenterNumber, @costCenterName,
                                 @ccOwnerName, @accountingPeriod, @fiscalYear, @contractNumber, @serviceCode, @allocatedService, @serviceMappingStatus)",
                            new
                            {
                                companyId, accountId, accountNumber = r.AccountNumber, expenseDescription = r.ExpenseDescription,
                                vendorId, vendorNumber = r.VendorNumber, vendorName = r.VendorName, amountUsd = r.AmountUsd.Value,
                                accountDescription = r.AccountDescription, spendCategory = r.SpendCategory, costCenterId,
                                costCenterNumber = r.CostCenterNumber, costCenterName = r.CostCenterName, ccOwnerName = r.CcOwnerName,
                                accountingPeriod = r.AccountingPeriod, fiscalYear = r.FiscalYear, contractNumber = r.ContractNumber,
                                serviceCode = r.ServiceCode, allocatedService = r.AllocatedService, serviceMappingStatus = r.ServiceMappingStatus
                            }, tx);
                        tables["Actuals"].Inserted++;
                    }
                }

                // ---- Budget (upsert by natural grain) ----
                if (budgetRows != null)
                {
                    foreach (var r in budgetRows)
                    {
                        var companyId = await ResolveCompanyAsync(r.Customer);
                        var accountId = await conn.QuerySingleOrDefaultAsync<int?>(
                            "SELECT AccountId FROM Accounts WHERE CompanyId = @companyId AND AccountNumber = @accountNumber",
                            new { companyId, accountNumber = r.AccountNumber }, tx);
                        var vendorId = r.VendorNumber == null ? null : await conn.QuerySingleOrDefaultAsync<int?>(
                            "SELECT VendorId FROM Vendors WHERE VendorNumber = @vendorNumber", new { vendorNumber = r.VendorNumber }, tx);
                        var costCenterId = await conn.QuerySingleOrDefaultAsync<int?>(
                            "SELECT CostCenterId FROM CostCenters WHERE CompanyId = @companyId AND CostCenterNumber = @costCenterNumber",
                            new { companyId, costCenterNumber = r.CostCenterNumber }, tx);

                        var keyParams = new
                        {
                            companyId, fiscalYear = r.FiscalYear, accountNumber = r.AccountNumber, costCenterNumber = r.CostCenterNumber,
                            vendorNumber = r.VendorNumber, contractNumber = r.ContractNumber
                        };

                        var updated = await conn.ExecuteAsync(
                            @"UPDATE Budget
                              SET AccountId = @accountId, AccountDescription = @accountDescription, ItemDescription = @itemDescription,
                                  CostCenterId = @costCenterId, CostCenterName = @costCenterName, CostCenterOwnerName = @costCenterOwnerName,
                                  VendorId = @vendorId, VendorName = @vendorName, SpendCategory = @spendCategory,
                                  Jan = @jan, Feb = @feb, Mar = @mar, Apr = @apr, May = @may, Jun = @jun,
                                  Jul = @jul, Aug = @aug, Sep = @sep, Oct = @oct, Nov = @nov, Dec = @dec, Total = @total
                              WHERE CompanyId = @companyId AND FiscalYear = @fiscalYear AND AccountNumber = @accountNumber
                                AND CostCenterNumber = @costCenterNumber
                                AND ISNULL(VendorNumber, '') = ISNULL(@vendorNumber, '')
                                AND ISNULL(ContractNumber, '') = ISNULL(@contractNumber, '')",
                            Merge(keyParams, new
                            {
                                accountId, accountDescription = r.AccountDescription, itemDescription = r.ItemDescription,
                                costCenterId, costCenterName = r.CostCenterName, costCenterOwnerName = r.CostCenterOwnerName,
                                vendorId, vendorName = r.VendorName, spendCategory = r.SpendCategory,
                                jan = r.Jan, feb = r.Feb, mar = r.Mar, apr = r.Apr, may = r.May, jun = r.Jun,
                                jul = r.Jul, aug = r.Aug, sep = r.Sep, oct = r.Oct, nov = r.Nov, dec = r.Dec, total = r.Total
                            }), tx);

                        if (updated == 0)
                        {
                            await conn.ExecuteAsync(
                                @"INSERT INTO Budget
                                    (CompanyId, FiscalYear, AccountId, AccountNumber, AccountDescription, ItemDescription,
                                     CostCenterId, CostCenterNumber, CostCenterName, CostCenterOwnerName, VendorId, VendorNumber,
                                     VendorName, SpendCategory, ContractNumber, Jan, Feb, Mar, Apr, May, Jun, Jul, Aug, Sep, Oct, Nov, Dec, Total)
                                  VALUES
                                    (@companyId, @fiscalYear, @accountId, @accountNumber, @accountDescription, @itemDescription,
                                     @costCenterId, @costCenterNumber, @costCenterName, @costCenterOwnerName, @vendorId, @vendorNumber,
                                     @vendorName, @spendCategory, @contractNumber, @jan, @feb, @mar, @apr, @may, @jun, @jul, @aug, @sep, @oct, @nov, @dec, @total)",
                                Merge(keyParams, new
                                {
                                    accountId, accountDescription = r.AccountDescription, itemDescription = r.ItemDescription,
                                    costCenterId, costCenterName = r.CostCenterName, costCenterOwnerName = r.CostCenterOwnerName,
                                    vendorId, vendorName = r.VendorName, spendCategory = r.SpendCategory,
                                    jan = r.Jan, feb = r.Feb, mar = r.Mar, apr = r.Apr, may = r.May, jun = r.Jun,
                                    jul = r.Jul, aug = r.Aug, sep = r.Sep, oct = r.Oct, nov = r.Nov, dec = r.Dec, total = r.Total
                                }), tx);
                            tables["Budget"].Inserted++;
                        }
                        else tables["Budget"].Updated++;
                    }
                }

                tx.Commit();
            }
        }

        return ImportResult.Ok(tables);
    }

    // Combines two anonymous-typed parameter objects into one DynamicParameters bag for Dapper.
    private static DynamicParameters Merge(object a, object b)
    {
        var p = new DynamicParameters();
        p.AddDynamicParams(a);
        p.AddDynamicParams(b);
        return p;
    }
}
}
