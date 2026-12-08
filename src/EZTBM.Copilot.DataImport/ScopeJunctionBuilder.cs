using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using System.Data;
using System.Data.SqlClient;

namespace EZTBM.Copilot.DataImport
{

public class UnmatchedOwner
{
    public string ScopeType { get; }
    public int CompanyId { get; }
    public string OwnerName { get; }
    public string NaturalKey { get; }

    public UnmatchedOwner(string ScopeType, int CompanyId, string OwnerName, string NaturalKey)
    {
        this.ScopeType = ScopeType;
        this.CompanyId = CompanyId;
        this.OwnerName = OwnerName;
        this.NaturalKey = NaturalKey;
    }
}

public class ScopeResult
{
    public int Matched { get; }
    public int Total { get; }
    public List<UnmatchedOwner> Unmatched { get; }

    public ScopeResult(int Matched, int Total, List<UnmatchedOwner> Unmatched)
    {
        this.Matched = Matched;
        this.Total = Total;
        this.Unmatched = Unmatched;
    }
}

// Builds UserCostCenterScope / UserServiceScope / UserBusinessUnitScope by matching
// each owned entity's Owner name (trimmed+lowercased) against the Users table,
// within the same company. Pure in-memory join against data already loaded this run.
public static class ScopeJunctionBuilder
{
    public static ScopeResult BuildCostCenterScope(
        SqlConnection conn,
        Dictionary<(int CompanyId, string NameLower), int> usersByName,
        IEnumerable<(int CostCenterId, int CompanyId, string OwnerName, string NaturalKey)> costCenters)
    {
        var table = SqlLoader.NewTable(("UserId", typeof(int)), ("CostCenterId", typeof(int)));
        var unmatched = new List<UnmatchedOwner>();
        int matched = 0, total = 0;
        foreach (var cc in costCenters)
        {
            total++;
            if (TryResolveOwner(usersByName, cc.CompanyId, cc.OwnerName, out var userId))
            {
                matched++;
                table.Rows.Add(userId, cc.CostCenterId);
            }
            else
            {
                unmatched.Add(new UnmatchedOwner("CostCenter", cc.CompanyId, cc.OwnerName ?? "", cc.NaturalKey));
            }
        }
        SqlLoader.BulkInsert(conn, "UserCostCenterScope", table);
        return new ScopeResult(matched, total, unmatched);
    }

    public static ScopeResult BuildServiceScope(
        SqlConnection conn,
        Dictionary<(int CompanyId, string NameLower), int> usersByName,
        IEnumerable<(int ServiceId, int CompanyId, string OwnerName, string NaturalKey)> services)
    {
        var table = SqlLoader.NewTable(("UserId", typeof(int)), ("ServiceId", typeof(int)));
        var unmatched = new List<UnmatchedOwner>();
        int matched = 0, total = 0;
        foreach (var svc in services)
        {
            total++;
            if (TryResolveOwner(usersByName, svc.CompanyId, svc.OwnerName, out var userId))
            {
                matched++;
                table.Rows.Add(userId, svc.ServiceId);
            }
            else
            {
                unmatched.Add(new UnmatchedOwner("Service", svc.CompanyId, svc.OwnerName ?? "", svc.NaturalKey));
            }
        }
        SqlLoader.BulkInsert(conn, "UserServiceScope", table);
        return new ScopeResult(matched, total, unmatched);
    }

    public static ScopeResult BuildBusinessUnitScope(
        SqlConnection conn,
        Dictionary<(int CompanyId, string NameLower), int> usersByName,
        IEnumerable<(int BusinessUnitId, int CompanyId, string OwnerName, string NaturalKey)> businessUnits)
    {
        var table = SqlLoader.NewTable(("UserId", typeof(int)), ("BusinessUnitId", typeof(int)));
        var unmatched = new List<UnmatchedOwner>();
        int matched = 0, total = 0;
        foreach (var bu in businessUnits)
        {
            total++;
            if (TryResolveOwner(usersByName, bu.CompanyId, bu.OwnerName, out var userId))
            {
                matched++;
                table.Rows.Add(userId, bu.BusinessUnitId);
            }
            else
            {
                unmatched.Add(new UnmatchedOwner("BusinessUnit", bu.CompanyId, bu.OwnerName ?? "", bu.NaturalKey));
            }
        }
        SqlLoader.BulkInsert(conn, "UserBusinessUnitScope", table);
        return new ScopeResult(matched, total, unmatched);
    }

    private static bool TryResolveOwner(
        Dictionary<(int CompanyId, string NameLower), int> usersByName,
        int companyId, string ownerName, out int userId)
    {
        userId = 0;
        if (string.IsNullOrWhiteSpace(ownerName)) return false;
        var key = (companyId, ownerName.Trim().ToLowerInvariant());
        return usersByName.TryGetValue(key, out userId);
    }
}
}
