using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

using ClosedXML.Excel;
using Dapper;
using System.Data.SqlClient;
using EZTBM.Copilot.AiService.Data;

namespace EZTBM.Copilot.AiService.Tests
{

/// <summary>
/// Covers the super-admin Excel import's append/update (not full-reload) behavior: upserts for
/// master/reference sheets, all-or-nothing validation, optional sheets, and the accepted
/// Actuals-always-appends tradeoff. Runs against LocalDbFixture's seeded database, which already
/// has A-Company with CC100 (owner "Alice"), Accounts A1-A4, Vendors V1-V5.
/// </summary>
public class DataImportRepositoryTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly DataImportRepository _repo;

    public DataImportRepositoryTests(LocalDbFixture fixture)
    {
        _fixture = fixture;
        _repo = new DataImportRepository(TestHelpers.ConnectionFactory(fixture));
    }

    private static XLWorkbook NewWorkbook() => new XLWorkbook();

    private static IXLWorksheet AddSheet(XLWorkbook wb, string name, string[] headers)
    {
        var ws = wb.Worksheets.Add(name);
        for (int c = 0; c < headers.Length; c++)
            ws.Cell(1, c + 1).Value = headers[c];
        return ws;
    }

    private static void AddRow(IXLWorksheet ws, int row, params object[] values)
    {
        for (int c = 0; c < values.Length; c++)
        {
            var v = values[c];
            if (v == null) continue;
            if (v is decimal d) ws.Cell(row, c + 1).Value = (double)d;
            else if (v is int i) ws.Cell(row, c + 1).Value = (double)i;
            else ws.Cell(row, c + 1).Value = v.ToString();
        }
    }

    [Fact]
    public async Task NewCostCenter_IsInserted()
    {
        using (var wb = NewWorkbook())
        {
            // Cost Centers is positional: Customer, CcNumber, CcName, (dup), CcOwner.
            var ws = AddSheet(wb, "Cost Centers", new[] { "Customer", "Cost Center Number", "Cost Center Name", "Cost Center Number", "CC Owner" });
            AddRow(ws, 2, "A-Company", "CC999", "New Cost Center", "CC999", "Nora");

            var result = await _repo.ImportAsync(wb);

            Assert.True(result.Success);
            Assert.Equal(1, result.Tables["CostCenters"].Inserted);
            Assert.Equal(0, result.Tables["CostCenters"].Updated);
        }

        using (var conn = new SqlConnection(_fixture.ConnectionString))
        {
            var row = await conn.QuerySingleAsync<(string CostCenterName, string CcOwnerName)>(
                "SELECT CostCenterName, CcOwnerName FROM CostCenters WHERE CompanyId = @c AND CostCenterNumber = 'CC999'",
                new { c = _fixture.CompanyAId });
            Assert.Equal("New Cost Center", row.CostCenterName);
            Assert.Equal("Nora", row.CcOwnerName);
        }
    }

    [Fact]
    public async Task ReUploadingExistingCostCenter_UpdatesInPlace_NoDuplicateRow()
    {
        using (var wb = NewWorkbook())
        {
            // CC100 already exists in the fixture (owner "Alice") -- same natural key, different owner.
            var ws = AddSheet(wb, "Cost Centers", new[] { "Customer", "Cost Center Number", "Cost Center Name", "Cost Center Number", "CC Owner" });
            AddRow(ws, 2, "A-Company", "CC100", "Infra", "CC100", "Zoe");

            var result = await _repo.ImportAsync(wb);

            Assert.True(result.Success);
            Assert.Equal(0, result.Tables["CostCenters"].Inserted);
            Assert.Equal(1, result.Tables["CostCenters"].Updated);
        }

        using (var conn = new SqlConnection(_fixture.ConnectionString))
        {
            var count = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM CostCenters WHERE CompanyId = @c AND CostCenterNumber = 'CC100'",
                new { c = _fixture.CompanyAId });
            Assert.Equal(1, count);

            var owner = await conn.ExecuteScalarAsync<string>(
                "SELECT CcOwnerName FROM CostCenters WHERE CompanyId = @c AND CostCenterNumber = 'CC100'",
                new { c = _fixture.CompanyAId });
            Assert.Equal("Zoe", owner);
        }

        // Restore the fixture's assumed owner so other tests sharing this fixture instance aren't affected.
        using (var conn = new SqlConnection(_fixture.ConnectionString))
        {
            await conn.ExecuteAsync(
                "UPDATE CostCenters SET CcOwnerName = 'Alice' WHERE CompanyId = @c AND CostCenterNumber = 'CC100'",
                new { c = _fixture.CompanyAId });
        }
    }

    [Fact]
    public async Task InvalidRow_RejectsEntireImport_NothingWritten()
    {
        int actualsCountBefore;
        using (var conn = new SqlConnection(_fixture.ConnectionString))
            actualsCountBefore = await conn.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM Actuals");

        using (var wb = NewWorkbook())
        {
            var ccWs = AddSheet(wb, "Cost Centers", new[] { "Customer", "Cost Center Number", "Cost Center Name", "Cost Center Number", "CC Owner" });
            AddRow(ccWs, 2, "A-Company", "CC888", "Valid Cost Center", "CC888", "Nina");

            var actualsWs = AddSheet(wb, "Actuals", new[]
            {
                "Customer", "Account Number", "Expense Description", "Vendor Number", "Amount (USD)", "Vendor Name",
                "Account Description", "Spend Category", "Cost Center Name", "Cost Center Number", "CC Owner",
                "Accounting Period", "Fiscal Year", "Contract Number", "Service Code", "Allocated Service", "Service Mapping Status",
            });
            // Missing Account Number (blank) -- should fail validation and abort the whole import,
            // including the otherwise-valid Cost Centers row above. Columns, in header order:
            // Customer, AccountNumber(blank!), ExpenseDescription, VendorNumber, AmountUSD, VendorName,
            // AccountDescription, SpendCategory, CostCenterName, CostCenterNumber, CCOwner,
            // AccountingPeriod, FiscalYear, ContractNumber, ServiceCode, AllocatedService, ServiceMappingStatus.
            AddRow(actualsWs, 2, "A-Company", null, "Bad row", null, 42m, null, null, null, null, "CC100", null, "Jan", 2024, null, null, null, null);

            var result = await _repo.ImportAsync(wb);

            Assert.False(result.Success);
            Assert.Contains(result.Errors, e => e.Sheet == "Actuals" && e.Row == 2);
        }

        using (var conn = new SqlConnection(_fixture.ConnectionString))
        {
            var ccExists = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM CostCenters WHERE CompanyId = @c AND CostCenterNumber = 'CC888'",
                new { c = _fixture.CompanyAId });
            Assert.Equal(0, ccExists);

            var actualsCountAfter = await conn.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM Actuals");
            Assert.Equal(actualsCountBefore, actualsCountAfter);
        }
    }

    [Fact]
    public async Task BudgetOnlySheet_Works_LeavesOtherTablesUntouched()
    {
        int costCenterCountBefore;
        using (var conn = new SqlConnection(_fixture.ConnectionString))
            costCenterCountBefore = await conn.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM CostCenters");

        using (var wb = NewWorkbook())
        {
            var ws = AddSheet(wb, "Budget", new[]
            {
                "Customer Name", "Fiscal Year", "Account Number", "Account Description", "Item Description",
                "Cost Center Number", "Cost Center Name", "Cost Center Owner", "Vendor Number", "Vendor Name",
                "Spend Category", "Contract Number", "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec", "Total",
            });
            AddRow(ws, 2, "A-Company", 2030, "A1", "Hardware", null, "CC100", "Infra", "Alice", null, null,
                null, null, 100m, 100m, 100m, 100m, 100m, 100m, 100m, 100m, 100m, 100m, 100m, 100m, 1200m);

            var result = await _repo.ImportAsync(wb);

            Assert.True(result.Success);
            Assert.Equal(1, result.Tables["Budget"].Inserted);
        }

        using (var conn = new SqlConnection(_fixture.ConnectionString))
        {
            var costCenterCountAfter = await conn.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM CostCenters");
            Assert.Equal(costCenterCountBefore, costCenterCountAfter);

            var total = await conn.ExecuteScalarAsync<decimal>(
                "SELECT Total FROM Budget WHERE CompanyId = @c AND FiscalYear = 2030 AND AccountNumber = 'A1' AND CostCenterNumber = 'CC100'",
                new { c = _fixture.CompanyAId });
            Assert.Equal(1200m, total);
        }
    }

    [Fact]
    public async Task UploadingActualsTwice_AppendsBothTimes_DoesNotDeduplicate()
    {
        var ws1Headers = new[]
        {
            "Customer", "Account Number", "Expense Description", "Vendor Number", "Amount (USD)", "Vendor Name",
            "Account Description", "Spend Category", "Cost Center Name", "Cost Center Number", "CC Owner",
            "Accounting Period", "Fiscal Year", "Contract Number", "Service Code", "Allocated Service", "Service Mapping Status",
        };

        XLWorkbook BuildIdenticalWorkbook()
        {
            var wb = NewWorkbook();
            var ws = AddSheet(wb, "Actuals", ws1Headers);
            // Columns, in header order: Customer, AccountNumber, ExpenseDescription, VendorNumber, AmountUSD,
            // VendorName, AccountDescription, SpendCategory, CostCenterName, CostCenterNumber, CCOwner,
            // AccountingPeriod, FiscalYear, ContractNumber, ServiceCode, AllocatedService, ServiceMappingStatus.
            AddRow(ws, 2, "A-Company", "A1", "Repeat row", "V1", 42m, "Acme", "Hardware", null, "Infra", "CC100", "Alice",
                "Jan", 2031, null, null, null, null);
            return wb;
        }

        int before;
        using (var conn = new SqlConnection(_fixture.ConnectionString))
            before = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM Actuals WHERE FiscalYear = 2031 AND AccountNumber = 'A1'");

        using (var wb = BuildIdenticalWorkbook())
        {
            var result = await _repo.ImportAsync(wb);
            Assert.True(result.Success);
            Assert.Equal(1, result.Tables["Actuals"].Inserted);
        }
        using (var wb = BuildIdenticalWorkbook())
        {
            var result = await _repo.ImportAsync(wb);
            Assert.True(result.Success);
            Assert.Equal(1, result.Tables["Actuals"].Inserted);
        }

        using (var conn = new SqlConnection(_fixture.ConnectionString))
        {
            var after = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM Actuals WHERE FiscalYear = 2031 AND AccountNumber = 'A1'");
            Assert.Equal(before + 2, after);
        }
    }
}
}
