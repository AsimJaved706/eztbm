using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using System.Data;
using System.Data.SqlClient;

namespace EZTBM.Copilot.DataImport
{

// Thin SqlBulkCopy wrapper. We build a DataTable with columns matching the
// destination table (minus identity columns) and bulk-copy it in one shot.
public static class SqlLoader
{
    public static void BulkInsert(SqlConnection conn, string tableName, DataTable table)
    {
        if (table.Rows.Count == 0) return;
        using (var bulk = new SqlBulkCopy(conn)
        {
            DestinationTableName = tableName,
            BatchSize = 2000,
        })
        {
            foreach (DataColumn col in table.Columns)
                bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);
            bulk.WriteToServer(table);
        }
    }

    public static DataTable NewTable(params (string Name, Type Type)[] columns)
    {
        var t = new DataTable();
        foreach (var (name, type) in columns)
            t.Columns.Add(name, Nullable.GetUnderlyingType(type) ?? type);
        return t;
    }

    public static object OrDbNull(object value) => value ?? DBNull.Value;
}
}
