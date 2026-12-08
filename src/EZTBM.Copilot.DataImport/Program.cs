using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using System.Data;
using ClosedXML.Excel;
using Dapper;
using EZTBM.Copilot.DataImport;
using System.Data.SqlClient;

namespace EZTBM.Copilot.DataImport
{
    // NOTE (admin role plan, see docs\lucky-snacking-seal.md "EZTBM Copilot — Admin Role" plan):
    // This tool is one-time seeding only. Once the Users admin screen (AiService
    // Controllers\UserAdminController.cs / Web Controllers\UsersController.cs) is in day-to-day
    // use, re-running this import will DELETE and re-insert Users/UserRoles/scope junctions from
    // the spreadsheet, silently overwriting any admin-made changes (new users, edited
    // roles/scope, deactivations). This is intentional -- the import's re-run-safety behavior
    // was NOT changed to accommodate the admin UI -- so only re-run it against a fresh/reset
    // database, never against a live database with admin-managed users on it.
    public class Program
    {
        public static void Main(string[] args)
        {
            // ---- Configuration (command-line args, defaulting to LocalDB) ----
            string connectionString = GetArg(args, "--connection")
                ?? @"Server=(localdb)\MSSQLLocalDB;Database=EZTBM_Copilot;Trusted_Connection=True;TrustServerCertificate=True;";
            string filePath = GetArg(args, "--file")
                ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "db", "seed", "PoC Data - v2.xlsx");
            filePath = Path.GetFullPath(filePath);

            Console.WriteLine($"Connection: {connectionString}");
            Console.WriteLine($"Spreadsheet: {filePath}");

            if (!File.Exists(filePath))
            {
                Console.WriteLine($"ERROR: spreadsheet not found at {filePath}");
                return;
            }

            using (var wb = new XLWorkbook(filePath))
            using (var conn = new SqlConnection(connectionString))
            {
                conn.Open();

                // ---- 1. Re-run safety: ordered DELETE in reverse-FK order ----
                Console.WriteLine("Clearing existing data (ordered DELETE, reverse FK order)...");
                foreach (var table in new[]
                {
                    "UserBusinessUnitScope", "UserServiceScope", "UserCostCenterScope",
                    "Budget", "Actuals",
                    "BusinessUnits", "ServiceCatalog", "Vendors", "Accounts", "CostCenters",
                    "UserRoles", "Users", "Companies"
                })
                {
                    conn.Execute($"DELETE FROM {table}");
                }

                // ---- 2. Companies (hardcoded, no sheet) ----
                Console.WriteLine("Inserting Companies...");
                var companySeed = new[]
                {
                    ("A-Company", "A-Company", "University"),
                    ("B-Company", "B-Company", "Hospital"),
                    ("C-Company", "C-Company", "Bank"),
                };
                foreach (var (code, name, kind) in companySeed)
                    conn.Execute("INSERT INTO Companies (Code, Name, Kind) VALUES (@code, @name, @kind)",
                        new { code, name, kind });

                var companyIdByCode = conn.Query("SELECT CompanyId, Code FROM Companies")
                    .ToDictionary(r => (string)r.Code, r => (int)r.CompanyId);

                // ---- 3. Users + UserRoles ----
                Console.WriteLine("Reading and inserting Users + UserRoles...");
                var userRows = Readers.ReadUsers(wb);
                var distinctUsers = userRows
                    .Select(u => (u.Customer, u.Name))
                    .Distinct()
                    .ToList();

                var usersTable = SqlLoader.NewTable(("CompanyId", typeof(int)), ("Name", typeof(string)));
                foreach (var (customer, name) in distinctUsers)
                    usersTable.Rows.Add(companyIdByCode[customer], name);
                SqlLoader.BulkInsert(conn, "Users", usersTable);

                var usersByName = conn.Query("SELECT UserId, CompanyId, Name FROM Users")
                    .ToDictionary(
                        r => ((int)r.CompanyId, ((string)r.Name).Trim().ToLowerInvariant()),
                        r => (int)r.UserId);

                var userIdByCompanyName = usersByName; // same shape, used for both roles and scope matching

                var rolesTable = SqlLoader.NewTable(("UserId", typeof(int)), ("Role", typeof(string)));
                var roleRowsSeen = new HashSet<(int, string)>();
                foreach (var u in userRows)
                {
                    var userId = userIdByCompanyName[(companyIdByCode[u.Customer], u.Name.Trim().ToLowerInvariant())];
                    if (roleRowsSeen.Add((userId, u.Role)))
                        rolesTable.Rows.Add(userId, u.Role);
                }
                SqlLoader.BulkInsert(conn, "UserRoles", rolesTable);

                // ---- 4. CostCenters / Accounts / Vendors / ServiceCatalog / BusinessUnits ----
                Console.WriteLine("Reading and inserting CostCenters...");
                var ccRows = Readers.ReadCostCenters(wb);
                var ccTable = SqlLoader.NewTable(
                    ("CompanyId", typeof(int)), ("CostCenterNumber", typeof(string)),
                    ("CostCenterName", typeof(string)), ("CcOwnerName", typeof(string)));
                foreach (var r in ccRows)
                    ccTable.Rows.Add(companyIdByCode[r.Customer], r.CcNumber, r.CcName, SqlLoader.OrDbNull(r.CcOwner));
                SqlLoader.BulkInsert(conn, "CostCenters", ccTable);

                Console.WriteLine("Reading and inserting Accounts...");
                var acctRows = Readers.ReadAccounts(wb);
                var acctTable = SqlLoader.NewTable(
                    ("CompanyId", typeof(int)), ("AccountNumber", typeof(string)), ("AccountDescription", typeof(string)),
                    ("Type", typeof(string)), ("FinanceCategory", typeof(string)));
                foreach (var r in acctRows)
                    acctTable.Rows.Add(companyIdByCode[r.Customer], r.AccountNumber, r.AccountDescription,
                        SqlLoader.OrDbNull(r.Type), SqlLoader.OrDbNull(r.FinanceCategory));
                SqlLoader.BulkInsert(conn, "Accounts", acctTable);

                Console.WriteLine("Reading and inserting Vendors...");
                var vendorRows = Readers.ReadVendors(wb);
                var vendorTable = SqlLoader.NewTable(("VendorNumber", typeof(string)), ("VendorName", typeof(string)));
                foreach (var r in vendorRows.GroupBy(v => v.VendorNumber).Select(g => g.First()))
                    vendorTable.Rows.Add(r.VendorNumber, r.VendorName);
                SqlLoader.BulkInsert(conn, "Vendors", vendorTable);

                Console.WriteLine("Reading and inserting ServiceCatalog...");
                var svcRows = Readers.ReadServiceCatalog(wb);
                var svcTable = SqlLoader.NewTable(
                    ("CompanyId", typeof(int)), ("CostCenterNumber", typeof(string)), ("CostCenterName", typeof(string)),
                    ("ServiceName", typeof(string)), ("ServiceOwnerName", typeof(string)), ("ConsumptionUnit", typeof(string)),
                    ("ServiceCategory", typeof(string)), ("ServiceCode", typeof(string)), ("FiscalYear", typeof(int)),
                    ("DirectCost", typeof(decimal)), ("LaborCost", typeof(decimal)), ("TotalInitialCost", typeof(decimal)));
                foreach (var r in svcRows)
                    svcTable.Rows.Add(companyIdByCode[r.Customer], SqlLoader.OrDbNull(r.CcNumber), SqlLoader.OrDbNull(r.CcName),
                        r.ServiceName, SqlLoader.OrDbNull(r.ServiceOwner), SqlLoader.OrDbNull(r.ConsumptionUnit),
                        SqlLoader.OrDbNull(r.ServiceCategory), r.ServiceCode, r.FiscalYear,
                        SqlLoader.OrDbNull(r.DirectCost), SqlLoader.OrDbNull(r.LaborCost), SqlLoader.OrDbNull(r.TotalInitialCost));
                SqlLoader.BulkInsert(conn, "ServiceCatalog", svcTable);

                Console.WriteLine("Reading and inserting BusinessUnits...");
                var buRows = Readers.ReadBusinessUnits(wb);
                var buTable = SqlLoader.NewTable(
                    ("CompanyId", typeof(int)), ("BuNumber", typeof(string)), ("BuName", typeof(string)), ("BuOwnerName", typeof(string)));
                foreach (var r in buRows)
                    buTable.Rows.Add(companyIdByCode[r.Customer], r.BuNumber, r.BuName, SqlLoader.OrDbNull(r.BuOwner));
                SqlLoader.BulkInsert(conn, "BusinessUnits", buTable);

                // ---- 5. In-memory lookup dictionaries built from what we just inserted ----
                var costCenterIdByKey = conn.Query("SELECT CostCenterId, CompanyId, CostCenterNumber FROM CostCenters")
                    .ToDictionary(r => ((int)r.CompanyId, (string)r.CostCenterNumber), r => (int)r.CostCenterId);
                var accountIdByKey = conn.Query("SELECT AccountId, CompanyId, AccountNumber FROM Accounts")
                    .ToDictionary(r => ((int)r.CompanyId, (string)r.AccountNumber), r => (int)r.AccountId);
                var vendorIdByNumber = conn.Query("SELECT VendorId, VendorNumber FROM Vendors")
                    .ToDictionary(r => (string)r.VendorNumber, r => (int)r.VendorId);

                // ---- 6. Actuals (resolve FKs in memory, then bulk insert) ----
                Console.WriteLine("Reading and inserting Actuals...");
                var actualsRows = Readers.ReadActuals(wb);
                var actualsTable = SqlLoader.NewTable(
                    ("CompanyId", typeof(int)), ("AccountId", typeof(int?)), ("AccountNumber", typeof(string)),
                    ("ExpenseDescription", typeof(string)), ("VendorId", typeof(int?)), ("VendorNumber", typeof(string)),
                    ("VendorName", typeof(string)), ("AmountUsd", typeof(decimal)), ("AccountDescription", typeof(string)),
                    ("SpendCategory", typeof(string)), ("CostCenterId", typeof(int?)), ("CostCenterNumber", typeof(string)),
                    ("CostCenterName", typeof(string)), ("CcOwnerName", typeof(string)), ("AccountingPeriod", typeof(string)),
                    ("FiscalYear", typeof(int)), ("ContractNumber", typeof(string)), ("ServiceCode", typeof(string)),
                    ("AllocatedService", typeof(string)), ("ServiceMappingStatus", typeof(string)));
                foreach (var r in actualsRows)
                {
                    var companyId = companyIdByCode[r.Customer];
                    var accountId = accountIdByKey.TryGetValue((companyId, r.AccountNumber), out var aId) ? (int?)aId : null;
                    var vendorId = r.VendorNumber != null && vendorIdByNumber.TryGetValue(r.VendorNumber, out var vId) ? (int?)vId : null;
                    var costCenterId = costCenterIdByKey.TryGetValue((companyId, r.CostCenterNumber), out var cId) ? (int?)cId : null;
                    actualsTable.Rows.Add(
                        companyId, SqlLoader.OrDbNull(accountId), r.AccountNumber, SqlLoader.OrDbNull(r.ExpenseDescription),
                        SqlLoader.OrDbNull(vendorId), SqlLoader.OrDbNull(r.VendorNumber), SqlLoader.OrDbNull(r.VendorName),
                        r.AmountUsd, SqlLoader.OrDbNull(r.AccountDescription), SqlLoader.OrDbNull(r.SpendCategory),
                        SqlLoader.OrDbNull(costCenterId), r.CostCenterNumber, SqlLoader.OrDbNull(r.CostCenterName),
                        SqlLoader.OrDbNull(r.CcOwnerName), r.AccountingPeriod, r.FiscalYear, SqlLoader.OrDbNull(r.ContractNumber),
                        SqlLoader.OrDbNull(r.ServiceCode), SqlLoader.OrDbNull(r.AllocatedService), SqlLoader.OrDbNull(r.ServiceMappingStatus));
                }
                SqlLoader.BulkInsert(conn, "Actuals", actualsTable);

                // ---- 7. Budget (same resolution pattern) ----
                Console.WriteLine("Reading and inserting Budget...");
                var budgetRows = Readers.ReadBudget(wb);
                var budgetTable = SqlLoader.NewTable(
                    ("CompanyId", typeof(int)), ("FiscalYear", typeof(int)), ("AccountId", typeof(int?)),
                    ("AccountNumber", typeof(string)), ("AccountDescription", typeof(string)), ("ItemDescription", typeof(string)),
                    ("CostCenterId", typeof(int?)), ("CostCenterNumber", typeof(string)), ("CostCenterName", typeof(string)),
                    ("CostCenterOwnerName", typeof(string)), ("VendorId", typeof(int?)), ("VendorNumber", typeof(string)),
                    ("VendorName", typeof(string)), ("SpendCategory", typeof(string)), ("ContractNumber", typeof(string)),
                    ("Jan", typeof(decimal)), ("Feb", typeof(decimal)), ("Mar", typeof(decimal)), ("Apr", typeof(decimal)),
                    ("May", typeof(decimal)), ("Jun", typeof(decimal)), ("Jul", typeof(decimal)), ("Aug", typeof(decimal)),
                    ("Sep", typeof(decimal)), ("Oct", typeof(decimal)), ("Nov", typeof(decimal)), ("Dec", typeof(decimal)),
                    ("Total", typeof(decimal)));
                foreach (var r in budgetRows)
                {
                    var companyId = companyIdByCode[r.Customer];
                    var accountId = accountIdByKey.TryGetValue((companyId, r.AccountNumber), out var aId) ? (int?)aId : null;
                    var vendorId = r.VendorNumber != null && vendorIdByNumber.TryGetValue(r.VendorNumber, out var vId) ? (int?)vId : null;
                    var costCenterId = costCenterIdByKey.TryGetValue((companyId, r.CostCenterNumber), out var cId) ? (int?)cId : null;
                    budgetTable.Rows.Add(
                        companyId, r.FiscalYear, SqlLoader.OrDbNull(accountId), r.AccountNumber,
                        SqlLoader.OrDbNull(r.AccountDescription), SqlLoader.OrDbNull(r.ItemDescription),
                        SqlLoader.OrDbNull(costCenterId), r.CostCenterNumber, SqlLoader.OrDbNull(r.CostCenterName),
                        SqlLoader.OrDbNull(r.CostCenterOwnerName), SqlLoader.OrDbNull(vendorId), SqlLoader.OrDbNull(r.VendorNumber),
                        SqlLoader.OrDbNull(r.VendorName), SqlLoader.OrDbNull(r.SpendCategory), SqlLoader.OrDbNull(r.ContractNumber),
                        SqlLoader.OrDbNull(r.Jan), SqlLoader.OrDbNull(r.Feb), SqlLoader.OrDbNull(r.Mar), SqlLoader.OrDbNull(r.Apr),
                        SqlLoader.OrDbNull(r.May), SqlLoader.OrDbNull(r.Jun), SqlLoader.OrDbNull(r.Jul), SqlLoader.OrDbNull(r.Aug),
                        SqlLoader.OrDbNull(r.Sep), SqlLoader.OrDbNull(r.Oct), SqlLoader.OrDbNull(r.Nov), SqlLoader.OrDbNull(r.Dec),
                        SqlLoader.OrDbNull(r.Total));
                }
                SqlLoader.BulkInsert(conn, "Budget", budgetTable);

                // ---- 8. Scope junctions (in-memory owner-name matching, within company) ----
                Console.WriteLine("Building scope junction tables (owner-name matching)...");
                var ccForScope = conn.Query("SELECT CostCenterId, CompanyId, CcOwnerName, CostCenterNumber FROM CostCenters")
                    .Select(r => ((int)r.CostCenterId, (int)r.CompanyId, (string)r.CcOwnerName, (string)r.CostCenterNumber));
                var ccScope = ScopeJunctionBuilder.BuildCostCenterScope(conn, usersByName, ccForScope);

                var svcForScope = conn.Query("SELECT ServiceId, CompanyId, ServiceOwnerName, ServiceCode FROM ServiceCatalog")
                    .Select(r => ((int)r.ServiceId, (int)r.CompanyId, (string)r.ServiceOwnerName, (string)r.ServiceCode));
                var serviceScope = ScopeJunctionBuilder.BuildServiceScope(conn, usersByName, svcForScope);

                var buForScope = conn.Query("SELECT BusinessUnitId, CompanyId, BuOwnerName, BuNumber FROM BusinessUnits")
                    .Select(r => ((int)r.BusinessUnitId, (int)r.CompanyId, (string)r.BuOwnerName, (string)r.BuNumber));
                var buScope = ScopeJunctionBuilder.BuildBusinessUnitScope(conn, usersByName, buForScope);

                // ---- 9. Reconciliation report ----
                ReconciliationReporter.Print(conn, ccScope, serviceScope, buScope);
            }
        }

        private static string GetArg(string[] argList, string name)
        {
            for (int i = 0; i < argList.Length - 1; i++)
                if (string.Equals(argList[i], name, StringComparison.OrdinalIgnoreCase))
                    return argList[i + 1];
            return null;
        }
    }
}
