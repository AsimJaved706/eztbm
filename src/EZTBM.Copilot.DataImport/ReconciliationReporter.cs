using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using Dapper;
using System.Data.SqlClient;

namespace EZTBM.Copilot.DataImport
{

public static class ReconciliationReporter
{
    private static readonly string[] Tables =
    {
        "Companies", "Users", "UserRoles", "CostCenters", "Accounts", "Vendors",
        "ServiceCatalog", "BusinessUnits", "Actuals", "Budget",
        "UserCostCenterScope", "UserServiceScope", "UserBusinessUnitScope"
    };

    public static void Print(
        SqlConnection conn,
        ScopeResult ccScope,
        ScopeResult serviceScope,
        ScopeResult buScope)
    {
        Console.WriteLine();
        Console.WriteLine("==================== RECONCILIATION SUMMARY ====================");

        Console.WriteLine();
        Console.WriteLine("Row counts per table:");
        foreach (var t in Tables)
        {
            var count = conn.ExecuteScalar<int>($"SELECT COUNT(*) FROM {t}");
            Console.WriteLine($"  {t,-25} {count}");
        }

        Console.WriteLine();
        Console.WriteLine("Total Actuals per company per fiscal year:");
        var totals = conn.Query(@"
            SELECT c.Code, a.FiscalYear, SUM(a.AmountUsd) AS Total
            FROM Actuals a
            JOIN Companies c ON c.CompanyId = a.CompanyId
            GROUP BY c.Code, a.FiscalYear
            ORDER BY c.Code, a.FiscalYear");
        foreach (var row in totals)
            Console.WriteLine($"  {row.Code,-12} FY{row.FiscalYear}  {row.Total:N2}");

        Console.WriteLine();
        Console.WriteLine("Unmatched owners:");
        PrintUnmatched(ccScope, "Cost Center");
        PrintUnmatched(serviceScope, "Service");
        PrintUnmatched(buScope, "Business Unit");
        if (ccScope.Unmatched.Count == 0 && serviceScope.Unmatched.Count == 0 && buScope.Unmatched.Count == 0)
            Console.WriteLine("  (none)");

        Console.WriteLine();
        Console.WriteLine("Sanity checks:");
        PrintSanity("15 Cost Center Owners matched", ccScope.Matched, 15);
        Console.WriteLine($"  Service Owner matches (informational, not asserted): {serviceScope.Matched}/{serviceScope.Total}");
        PrintSanity("18 BU Owners matched", buScope.Matched, 18);

        Console.WriteLine("===================================================================");
    }

    private static void PrintUnmatched(ScopeResult result, string label)
    {
        foreach (var u in result.Unmatched)
            Console.WriteLine($"  WARNING [{label}] CompanyId={u.CompanyId} NaturalKey={u.NaturalKey} Owner='{u.OwnerName}' has no matching user");
    }

    private static void PrintSanity(string label, int matched, int expected)
    {
        var status = matched == expected ? "PASS" : "FAIL";
        Console.WriteLine($"  {status}: {label}: {matched}/{expected}");
    }
}
}
