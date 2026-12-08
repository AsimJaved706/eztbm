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

using System.Globalization;
using System.Text;

namespace EZTBM.Copilot.Web.Services
{

/// <summary>
/// Minimal CSV writer for the Log/ApiLog "Export to Excel" buttons. This is a small PoC with no
/// CSV library referenced anywhere in the solution, so this hand-rolled escaping helper (quote
/// fields containing commas/quotes/newlines, double up internal quotes per RFC 4180) stands in
/// for one rather than adding a new NuGet package.
/// </summary>
public static class CsvWriter
{
    public static byte[] Write(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object>> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", headers.Select(Escape)));
        foreach (var row in rows)
            sb.AppendLine(string.Join(",", row.Select(v => Escape(Format(v)))));

        // UTF-8 with BOM so Excel detects the encoding correctly.
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(sb.ToString());
    }

    private static string Format(object value)
    {
        if (value == null) return "";
        if (value is DateTime dt) return dt.ToString("u", CultureInfo.InvariantCulture);
        if (value is decimal d) return d.ToString(CultureInfo.InvariantCulture);
        return value.ToString() ?? "";
    }

    private static string Escape(string field)
    {
        if (field.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0)
            return field;

        return "\"" + field.Replace("\"", "\"\"") + "\"";
    }
}
}
