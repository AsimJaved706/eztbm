using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

using Dapper;
using System.Data.SqlClient;

namespace EZTBM.Copilot.AiService.Tests
{

/// <summary>
/// Stands up an isolated LocalDB database per test class (unique name, created in
/// InitializeAsync, dropped in DisposeAsync), runs the real db/001-003 schema scripts, then
/// inserts a small hand-built dataset with amounts chosen so totals/share_of_total are easy
/// to hand-verify.
///
/// Design choice: one fresh DB per IClassFixture instance (xUnit creates one instance per test
/// class) rather than a single shared DB with per-test transactions. Reasoning: several tests
/// need the resolver to run full SELECTs (TOP N, GROUP BY, SUM) that are easiest to reason
/// about against a known-committed dataset, and the dataset here is tiny so the extra
/// CREATE/DROP DATABASE cost per class is negligible. A GUID-suffixed DB name means test
/// classes can run in parallel without colliding.
///
/// Seed data (all amounts in whole USD, no cents, to keep MoneyMath rounding checks simple):
///
/// Companies: A-Company (CompanyId exposed as CompanyAId), B-Company (CompanyBId).
///
/// Company A:
///   CostCenters: CC100 "Infra" (owner Alice), CC200 "Network" (owner Bob)
///   ServiceCatalog: SVC100 "Hosting" FY2024 (owner Sam)
///   BusinessUnits: BU100 "Research" (owner Beth)
///   Users + roles + explicit scope junctions (hand-inserted, not name-matched):
///     Alice  - Cost Center Owner -> scoped to CC100
///     Bob    - Cost Center Owner -> scoped to CC200
///     Sam    - Service Owner (only role) -> scoped to SVC100 (no CC scope at all)
///     Beth   - Business Unit Owner (only role) -> scoped to BU100 (no CC/Service scope at all)
///     Cio    - CIO (full company access; no explicit scope rows needed)
///     Mo     - Cost Center Owner (scoped to CC200) + Service Owner (scoped to SVC100) [multi-role]
///   Actuals:
///     FY2024 CC100: Acme/A1 $1000, Globex/A2 $500          -> CC100 FY2024 total = $1500
///     FY2023 CC100: Acme/A1 $800                           -> CC100 FY2023 total = $800
///     FY2024 CC200 (ServiceCode=SVC100): Umbrella/A3 $200  -> contributes to both CC200 and SVC100 totals
///     FY2024 CC200 (no ServiceCode): Initech/A4 $300       -> CC200 FY2024 total = $200 + $300 = $500
///                                                              SVC100 FY2024 total (via ServiceCode) = $200
///     => Full-company (CIO) FY2024 total = $1500 + $500 = $2000
///
///   Record-level OwnerUserId override rows (client requirement, post-Iteration-1) -- placed in
///   FY/cost-center combinations no other test touches, so they can't silently change an existing
///   total:
///     FY2025 CC100: Globex/A2 $75, OwnerUserId = Bob   -- CC100 is NOT in Bob's scope (he only
///       has CC200), so this proves the "out-of-scope cost center, but I own a record there"
///       RestrictToOwnedOnly path.
///     FY2026 CC100: Umbrella/A3 $150, OwnerUserId = Beth -- Beth (Business Unit Owner only, zero
///       Cost-Center/Service scope at all) proves the "zero scope, but I own a record somewhere"
///       path, which previously always denied outright. Deliberately NOT placed in CC200 (Bob's
///       cost center) -- ownership never restricts a normal in-scope user's view of their own
///       cost center, so a row placed there would correctly start showing up in Bob's own
///       CC200 totals too, which would collide with his existing FY2023-is-empty assumptions.
///
/// Company B:
///   CostCenters: X100 "Imaging" (owner BobB)
///   Users: BobB - Cost Center Owner -> scoped to X100
///   Actuals: FY2024 X100: Zcorp/B1 $5000
/// </summary>
public class LocalDbFixture : IAsyncLifetime
{
    private const string MasterConnectionString =
        "Server=(localdb)\\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True;";

    private readonly string _dbName = $"EZTBM_Copilot_Test_{Guid.NewGuid():N}";

    public string ConnectionString { get; private set; } = string.Empty;

    public int CompanyAId { get; private set; }
    public int CompanyBId { get; private set; }

    public int Cc100Id { get; private set; }
    public int Cc200Id { get; private set; }
    public int X100Id { get; private set; }
    public int Svc100Id { get; private set; }
    public int Bu100Id { get; private set; }

    public int AliceUserId { get; private set; }
    public int BobUserId { get; private set; }
    public int SamUserId { get; private set; }
    public int BethUserId { get; private set; }
    public int CioUserId { get; private set; }
    public int MoUserId { get; private set; }
    public int BobBUserId { get; private set; }

    /// <summary>Company B's own CIO -- proves "any company's admin" for SettingsController (not company-scoped) vs. UsageController (company-scoped, see plan section 2 of the Settings/Usage plan).</summary>
    public int CioBUserId { get; private set; }

    public async Task InitializeAsync()
    {
        using (var master = new SqlConnection(MasterConnectionString))
        {
            await master.OpenAsync();
            await master.ExecuteAsync($"CREATE DATABASE [{_dbName}]");
        }

        ConnectionString = $"Server=(localdb)\\MSSQLLocalDB;Database={_dbName};Trusted_Connection=True;TrustServerCertificate=True;";

        var dbDir = ResolveDbScriptsDir();
        using (var conn = new SqlConnection(ConnectionString))
        {
            await conn.OpenAsync();

            foreach (var file in new[] { "001_schema_business.sql", "002_schema_scope_junctions.sql", "003_schema_app.sql", "004_users_admin.sql", "005_app_settings.sql", "006_api_call_log.sql", "007_actuals_owner_user.sql", "008_budget_owner_user.sql" })
            {
                var sql = await File.ReadAllTextAsync(Path.Combine(dbDir, file));
                await conn.ExecuteAsync(sql);
            }

            await SeedAsync(conn);
        }
    }

    public async Task DisposeAsync()
    {
        using (var master = new SqlConnection(MasterConnectionString))
        {
            await master.OpenAsync();
            await master.ExecuteAsync(
                $"ALTER DATABASE [{_dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_dbName}];");
        }
    }

    private static string ResolveDbScriptsDir()
    {
        // Walk up from the test assembly's output dir until we find the repo's db\ folder.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "db");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "001_schema_business.sql")))
                return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the repo's db\\ folder from the test output directory.");
    }

    private async Task SeedAsync(SqlConnection conn)
    {
        CompanyAId = await conn.ExecuteScalarAsync<int>(
            "INSERT INTO Companies (Code, Name, Kind) OUTPUT INSERTED.CompanyId VALUES ('A-Company', 'A Company', 'University')");
        CompanyBId = await conn.ExecuteScalarAsync<int>(
            "INSERT INTO Companies (Code, Name, Kind) OUTPUT INSERTED.CompanyId VALUES ('B-Company', 'B Company', 'Hospital')");

        Cc100Id = await conn.ExecuteScalarAsync<int>(
            "INSERT INTO CostCenters (CompanyId, CostCenterNumber, CostCenterName, CcOwnerName) OUTPUT INSERTED.CostCenterId VALUES (@c, 'CC100', 'Infra', 'Alice')",
            new { c = CompanyAId });
        Cc200Id = await conn.ExecuteScalarAsync<int>(
            "INSERT INTO CostCenters (CompanyId, CostCenterNumber, CostCenterName, CcOwnerName) OUTPUT INSERTED.CostCenterId VALUES (@c, 'CC200', 'Network', 'Bob')",
            new { c = CompanyAId });
        X100Id = await conn.ExecuteScalarAsync<int>(
            "INSERT INTO CostCenters (CompanyId, CostCenterNumber, CostCenterName, CcOwnerName) OUTPUT INSERTED.CostCenterId VALUES (@c, 'X100', 'Imaging', 'BobB')",
            new { c = CompanyBId });

        // DirectCost/LaborCost set (TotalInitialCost left NULL) so GetServiceTcoToolTests can
        // verify the tco = DirectCost + LaborCost fallback calc, not just the explicit-column path.
        Svc100Id = await conn.ExecuteScalarAsync<int>(
            @"INSERT INTO ServiceCatalog (CompanyId, CostCenterNumber, CostCenterName, ServiceName, ServiceOwnerName, ServiceCode, FiscalYear, DirectCost, LaborCost)
              OUTPUT INSERTED.ServiceId
              VALUES (@c, 'CC200', 'Network', 'Hosting', 'Sam', 'SVC100', 2024, 100, 50)",
            new { c = CompanyAId });

        Bu100Id = await conn.ExecuteScalarAsync<int>(
            "INSERT INTO BusinessUnits (CompanyId, BuNumber, BuName, BuOwnerName) OUTPUT INSERTED.BusinessUnitId VALUES (@c, 'BU100', 'Research', 'Beth')",
            new { c = CompanyAId });

        AliceUserId = await InsertUserAsync(conn, CompanyAId, "Alice");
        BobUserId = await InsertUserAsync(conn, CompanyAId, "Bob");
        SamUserId = await InsertUserAsync(conn, CompanyAId, "Sam");
        BethUserId = await InsertUserAsync(conn, CompanyAId, "Beth");
        CioUserId = await InsertUserAsync(conn, CompanyAId, "Cio");
        MoUserId = await InsertUserAsync(conn, CompanyAId, "Mo");
        BobBUserId = await InsertUserAsync(conn, CompanyBId, "BobB");
        CioBUserId = await InsertUserAsync(conn, CompanyBId, "CioB");

        await InsertRoleAsync(conn, AliceUserId, "Cost Center Owner");
        await InsertRoleAsync(conn, BobUserId, "Cost Center Owner");
        await InsertRoleAsync(conn, SamUserId, "Service Owner");
        await InsertRoleAsync(conn, BethUserId, "Business Unit Owner");
        await InsertRoleAsync(conn, CioUserId, "CIO");
        await InsertRoleAsync(conn, MoUserId, "Cost Center Owner");
        await InsertRoleAsync(conn, MoUserId, "Service Owner");
        await InsertRoleAsync(conn, BobBUserId, "Cost Center Owner");
        await InsertRoleAsync(conn, CioBUserId, "CIO");

        await conn.ExecuteAsync("INSERT INTO UserCostCenterScope (UserId, CostCenterId) VALUES (@u, @c)",
            new[]
            {
                new { u = AliceUserId, c = Cc100Id },
                new { u = BobUserId, c = Cc200Id },
                new { u = MoUserId, c = Cc200Id },
                new { u = BobBUserId, c = X100Id },
            });

        await conn.ExecuteAsync("INSERT INTO UserServiceScope (UserId, ServiceId) VALUES (@u, @s)",
            new[]
            {
                new { u = SamUserId, s = Svc100Id },
                new { u = MoUserId, s = Svc100Id },
            });

        await conn.ExecuteAsync("INSERT INTO UserBusinessUnitScope (UserId, BusinessUnitId) VALUES (@u, @b)",
            new { u = BethUserId, b = Bu100Id });

        // Accounts
        var a1 = await InsertAccountAsync(conn, CompanyAId, "A1", "Hardware");
        var a2 = await InsertAccountAsync(conn, CompanyAId, "A2", "Software");
        var a3 = await InsertAccountAsync(conn, CompanyAId, "A3", "Hosting Service");
        var a4 = await InsertAccountAsync(conn, CompanyAId, "A4", "Network Lease");
        var b1 = await InsertAccountAsync(conn, CompanyBId, "B1", "Imaging Equipment");

        // Vendors (global)
        var acme = await InsertVendorAsync(conn, "V1", "Acme");
        var globex = await InsertVendorAsync(conn, "V2", "Globex");
        var initech = await InsertVendorAsync(conn, "V3", "Initech");
        var umbrella = await InsertVendorAsync(conn, "V4", "Umbrella");
        var zcorp = await InsertVendorAsync(conn, "V5", "Zcorp");

        // Actuals
        await InsertActualAsync(conn, CompanyAId, Cc100Id, "CC100", a1, "A1", "Hardware", acme, "V1", "Acme", 1000m, 2024, null);
        await InsertActualAsync(conn, CompanyAId, Cc100Id, "CC100", a2, "A2", "Software", globex, "V2", "Globex", 500m, 2024, null);
        await InsertActualAsync(conn, CompanyAId, Cc100Id, "CC100", a1, "A1", "Hardware", acme, "V1", "Acme", 800m, 2023, null);
        await InsertActualAsync(conn, CompanyAId, Cc200Id, "CC200", a3, "A3", "Hosting Service", umbrella, "V4", "Umbrella", 200m, 2024, "SVC100");
        await InsertActualAsync(conn, CompanyAId, Cc200Id, "CC200", a4, "A4", "Network Lease", initech, "V3", "Initech", 300m, 2024, null);
        await InsertActualAsync(conn, CompanyBId, X100Id, "X100", b1, "B1", "Imaging Equipment", zcorp, "V5", "Zcorp", 5000m, 2024, null);

        // OwnerUserId override rows -- see the class doc comment above.
        await InsertActualAsync(conn, CompanyAId, Cc100Id, "CC100", a2, "A2", "Software", globex, "V2", "Globex", 75m, 2025, null, ownerUserId: BobUserId);
        await InsertActualAsync(conn, CompanyAId, Cc100Id, "CC100", a3, "A3", "Hosting Service", umbrella, "V4", "Umbrella", 150m, 2026, null, ownerUserId: BethUserId);

        // Budget -- second transaction table (client-invited addition), same OwnerUserId override
        // semantics as Actuals, deliberately mirroring the Actuals fixture shape for easy comparison.
        await InsertBudgetAsync(conn, CompanyAId, Cc100Id, "CC100", a1, "A1", "Hardware", acme, "V1", "Acme", 1200m, 2024, null);
        await InsertBudgetAsync(conn, CompanyAId, Cc200Id, "CC200", a4, "A4", "Network Lease", initech, "V3", "Initech", 400m, 2024, null);
        await InsertBudgetAsync(conn, CompanyBId, X100Id, "X100", b1, "B1", "Imaging Equipment", zcorp, "V5", "Zcorp", 6000m, 2024, null);

        // Budget OwnerUserId override: Bob owns a Budget row in CC100 (he's only scoped to CC200),
        // same cost-center/fiscal-year as the Actuals override row above but a distinct amount so
        // the two tools' totals can never be confused with one another in a test assertion.
        await InsertBudgetAsync(conn, CompanyAId, Cc100Id, "CC100", a2, "A2", "Software", globex, "V2", "Globex", 90m, 2025, ownerUserId: BobUserId);
    }

    private static async Task<int> InsertUserAsync(SqlConnection conn, int companyId, string name) =>
        await conn.ExecuteScalarAsync<int>(
            "INSERT INTO Users (CompanyId, Name) OUTPUT INSERTED.UserId VALUES (@companyId, @name)",
            new { companyId, name });

    private static Task InsertRoleAsync(SqlConnection conn, int userId, string role) =>
        conn.ExecuteAsync("INSERT INTO UserRoles (UserId, Role) VALUES (@userId, @role)", new { userId, role });

    private static async Task<int> InsertAccountAsync(SqlConnection conn, int companyId, string number, string description) =>
        await conn.ExecuteScalarAsync<int>(
            "INSERT INTO Accounts (CompanyId, AccountNumber, AccountDescription) OUTPUT INSERTED.AccountId VALUES (@companyId, @number, @description)",
            new { companyId, number, description });

    private static async Task<int> InsertVendorAsync(SqlConnection conn, string number, string name) =>
        await conn.ExecuteScalarAsync<int>(
            "INSERT INTO Vendors (VendorNumber, VendorName) OUTPUT INSERTED.VendorId VALUES (@number, @name)",
            new { number, name });

    private static Task InsertActualAsync(
        SqlConnection conn, int companyId, int costCenterId, string costCenterNumber,
        int accountId, string accountNumber, string accountDescription,
        int vendorId, string vendorNumber, string vendorName, decimal amount, int fiscalYear, string serviceCode,
        int? ownerUserId = null) =>
        conn.ExecuteAsync(
            @"INSERT INTO Actuals
                (CompanyId, AccountId, AccountNumber, VendorId, VendorNumber, VendorName, AmountUsd,
                 AccountDescription, CostCenterId, CostCenterNumber, AccountingPeriod, FiscalYear, ServiceCode, OwnerUserId)
              VALUES
                (@companyId, @accountId, @accountNumber, @vendorId, @vendorNumber, @vendorName, @amount,
                 @accountDescription, @costCenterId, @costCenterNumber, 'Jan', @fiscalYear, @serviceCode, @ownerUserId)",
            new
            {
                companyId, accountId, accountNumber, vendorId, vendorNumber, vendorName, amount,
                accountDescription, costCenterId, costCenterNumber, fiscalYear, serviceCode, ownerUserId
            });

    private static Task InsertBudgetAsync(
        SqlConnection conn, int companyId, int costCenterId, string costCenterNumber,
        int accountId, string accountNumber, string accountDescription,
        int vendorId, string vendorNumber, string vendorName, decimal total, int fiscalYear,
        int? ownerUserId = null) =>
        conn.ExecuteAsync(
            @"INSERT INTO Budget
                (CompanyId, AccountId, AccountNumber, VendorId, VendorNumber, VendorName, Total,
                 AccountDescription, CostCenterId, CostCenterNumber, FiscalYear, OwnerUserId)
              VALUES
                (@companyId, @accountId, @accountNumber, @vendorId, @vendorNumber, @vendorName, @total,
                 @accountDescription, @costCenterId, @costCenterNumber, @fiscalYear, @ownerUserId)",
            new
            {
                companyId, accountId, accountNumber, vendorId, vendorNumber, vendorName, total,
                accountDescription, costCenterId, costCenterNumber, fiscalYear, ownerUserId
            });
}
}
