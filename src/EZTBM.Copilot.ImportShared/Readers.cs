using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using ClosedXML.Excel;

namespace EZTBM.Copilot.ImportShared
{

// Readers for each of the 8 sheets we import.
// Cost Centers / Accounts / Vendors have duplicate-named header columns, so those
// are read by fixed column position. The rest use a name->index header map
// (robust to column reordering).
public static class Readers
{
    // The 8 sheet names Readers/DataImportRepository know how to process. Any other
    // sheet present in an uploaded workbook is ignored, not an error.
    public static readonly string[] KnownSheetNames =
    {
        "Cost Centers", "Accounts", "Vendors", "Service Catalog",
        "Business Units", "Users", "Actuals", "Budget",
    };

    public static bool TryGetSheet(this IXLWorkbook wb, string name, out IXLWorksheet worksheet)
    {
        worksheet = wb.Worksheets.FirstOrDefault(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase));
        return worksheet != null;
    }

    private static Dictionary<string, int> HeaderMap(IXLWorksheet ws)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var lastCol = ws.LastColumnUsed().ColumnNumber();
        for (int c = 1; c <= lastCol; c++)
        {
            var name = ws.Cell(1, c).GetString().Trim();
            if (!string.IsNullOrEmpty(name) && !map.ContainsKey(name)) map[name] = c;
        }
        return map;
    }

    private static string S(IXLWorksheet ws, int row, Dictionary<string, int> map, string col)
        => map.TryGetValue(col, out var c) ? NullIfEmpty(ws.Cell(row, c).GetString()) : null;

    private static string NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static decimal? D(IXLWorksheet ws, int row, Dictionary<string, int> map, string col)
    {
        if (!map.TryGetValue(col, out var c)) return null;
        var cell = ws.Cell(row, c);
        return cell.TryGetValue(out double d) ? (decimal?)d : null;
    }

    private static int I(IXLWorksheet ws, int row, Dictionary<string, int> map, string col)
    {
        if (!map.TryGetValue(col, out var c)) return 0;
        var cell = ws.Cell(row, c);
        return cell.TryGetValue(out int i) ? i : (int)cell.GetDouble();
    }

    public static List<CostCenterRow> ReadCostCenters(IXLWorksheet ws)
    {
        var last = ws.LastRowUsed().RowNumber();
        var rows = new List<CostCenterRow>();
        for (int r = 2; r <= last; r++)
        {
            var customer = ws.Cell(r, 1).GetString().Trim();
            if (string.IsNullOrEmpty(customer)) continue;
            rows.Add(new CostCenterRow(
                r,
                customer,
                ws.Cell(r, 2).GetString().Trim(),
                ws.Cell(r, 3).GetString().Trim(),
                NullIfEmpty(ws.Cell(r, 5).GetString())));
        }
        return rows;
    }

    public static List<AccountRow> ReadAccounts(IXLWorksheet ws)
    {
        var last = ws.LastRowUsed().RowNumber();
        var rows = new List<AccountRow>();
        for (int r = 2; r <= last; r++)
        {
            var customer = ws.Cell(r, 1).GetString().Trim();
            if (string.IsNullOrEmpty(customer)) continue;
            rows.Add(new AccountRow(
                r,
                customer,
                ws.Cell(r, 2).GetString().Trim(),
                ws.Cell(r, 3).GetString().Trim(),
                NullIfEmpty(ws.Cell(r, 5).GetString()),
                NullIfEmpty(ws.Cell(r, 6).GetString())));
        }
        return rows;
    }

    public static List<VendorRow> ReadVendors(IXLWorksheet ws)
    {
        var last = ws.LastRowUsed().RowNumber();
        var rows = new List<VendorRow>();
        for (int r = 2; r <= last; r++)
        {
            var vendorNumber = ws.Cell(r, 1).GetString().Trim();
            if (string.IsNullOrEmpty(vendorNumber)) continue;
            rows.Add(new VendorRow(r, vendorNumber, ws.Cell(r, 2).GetString().Trim()));
        }
        return rows;
    }

    public static List<ServiceCatalogRow> ReadServiceCatalog(IXLWorksheet ws)
    {
        var map = HeaderMap(ws);
        var last = ws.LastRowUsed().RowNumber();
        var rows = new List<ServiceCatalogRow>();
        for (int r = 2; r <= last; r++)
        {
            var customer = S(ws, r, map, "Customer");
            if (customer is null) continue;
            rows.Add(new ServiceCatalogRow(
                r,
                customer,
                S(ws, r, map, "Cost Center Number"),
                S(ws, r, map, "Cost Center Name"),
                S(ws, r, map, "Services") ?? "",
                S(ws, r, map, "Service Owner"),
                S(ws, r, map, "Consumption Unit"),
                S(ws, r, map, "Service Category"),
                S(ws, r, map, "Service Code") ?? "",
                I(ws, r, map, "Fiscal Year"),
                D(ws, r, map, "Direct Cost"),
                D(ws, r, map, "Labor Cost"),
                D(ws, r, map, "Total Initial Cost")));
        }
        return rows;
    }

    public static List<BusinessUnitRow> ReadBusinessUnits(IXLWorksheet ws)
    {
        var map = HeaderMap(ws);
        var last = ws.LastRowUsed().RowNumber();
        var rows = new List<BusinessUnitRow>();
        for (int r = 2; r <= last; r++)
        {
            var customer = S(ws, r, map, "Customer");
            if (customer is null) continue;
            rows.Add(new BusinessUnitRow(
                r,
                customer,
                S(ws, r, map, "BU Number") ?? "",
                S(ws, r, map, "BU Name") ?? "",
                S(ws, r, map, "BU Owner")));
        }
        return rows;
    }

    public static List<UserRow> ReadUsers(IXLWorksheet ws)
    {
        var map = HeaderMap(ws);
        var last = ws.LastRowUsed().RowNumber();
        var rows = new List<UserRow>();
        for (int r = 2; r <= last; r++)
        {
            var customer = S(ws, r, map, "Customer");
            if (customer is null) continue;
            rows.Add(new UserRow(r, customer, S(ws, r, map, "User") ?? "", S(ws, r, map, "Role") ?? ""));
        }
        return rows;
    }

    public static List<ActualsRow> ReadActuals(IXLWorksheet ws)
    {
        var map = HeaderMap(ws);
        var last = ws.LastRowUsed().RowNumber();
        var rows = new List<ActualsRow>(last - 1);
        for (int r = 2; r <= last; r++)
        {
            var customer = S(ws, r, map, "Customer");
            if (customer is null) continue;
            rows.Add(new ActualsRow(
                r,
                S(ws, r, map, "Account Number") ?? "",
                S(ws, r, map, "Expense Description"),
                S(ws, r, map, "Vendor Number"),
                D(ws, r, map, "Amount (USD)"),
                S(ws, r, map, "Vendor Name"),
                S(ws, r, map, "Account Description"),
                S(ws, r, map, "Spend Category"),
                S(ws, r, map, "Cost Center Name"),
                S(ws, r, map, "Cost Center Number") ?? "",
                S(ws, r, map, "CC Owner"),
                S(ws, r, map, "Accounting Period") ?? "",
                I(ws, r, map, "Fiscal Year"),
                customer,
                S(ws, r, map, "Contract Number"),
                S(ws, r, map, "Service Code"),
                S(ws, r, map, "Allocated Service"),
                S(ws, r, map, "Service Mapping Status")));
        }
        return rows;
    }

    public static List<BudgetRow> ReadBudget(IXLWorksheet ws)
    {
        var map = HeaderMap(ws);
        var last = ws.LastRowUsed().RowNumber();
        var rows = new List<BudgetRow>(last - 1);
        for (int r = 2; r <= last; r++)
        {
            var customer = S(ws, r, map, "Customer Name");
            if (customer is null) continue;
            rows.Add(new BudgetRow(
                r,
                customer,
                I(ws, r, map, "Fiscal Year"),
                S(ws, r, map, "Account Number") ?? "",
                S(ws, r, map, "Account Description"),
                S(ws, r, map, "Item Description"),
                S(ws, r, map, "Cost Center Number") ?? "",
                S(ws, r, map, "Cost Center Name"),
                S(ws, r, map, "Cost Center Owner"),
                S(ws, r, map, "Vendor Number"),
                S(ws, r, map, "Vendor Name"),
                S(ws, r, map, "Spend Category"),
                S(ws, r, map, "Contract Number"),
                D(ws, r, map, "Jan"), D(ws, r, map, "Feb"), D(ws, r, map, "Mar"), D(ws, r, map, "Apr"),
                D(ws, r, map, "May"), D(ws, r, map, "Jun"), D(ws, r, map, "Jul"), D(ws, r, map, "Aug"),
                D(ws, r, map, "Sep"), D(ws, r, map, "Oct"), D(ws, r, map, "Nov"), D(ws, r, map, "Dec"),
                D(ws, r, map, "Total")));
        }
        return rows;
    }
}
}
