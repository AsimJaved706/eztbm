using System.Text;
using System.Text.RegularExpressions;

namespace EZTBM.Copilot.Web.Services
{
    /// <summary>
    /// Minimal regex-based markdown-to-HTML converter -- no markdown library referenced anywhere
    /// in this solution, consistent with chat.js's own hand-rolled markdown-table-to-HTML
    /// converter on the client side. Handles exactly what the API/use-case docs actually use:
    /// headers, bold, inline code, fenced code blocks, tables, horizontal rules, and bullet lists.
    /// Not a general-purpose markdown engine -- do not feed it arbitrary user content.
    /// </summary>
    public static class MarkdownRenderer
    {
        public static string ToHtml(string markdown)
        {
            var lines = markdown.Replace("\r\n", "\n").Split('\n');
            var html = new StringBuilder();
            var inTable = false;
            var tableHeaderRowDone = false;
            var inList = false;
            var inCodeBlock = false;

            foreach (var rawLine in lines)
            {
                var line = rawLine;

                if (line.TrimStart().StartsWith("```"))
                {
                    if (inCodeBlock) { html.AppendLine("</code></pre>"); inCodeBlock = false; }
                    else { CloseList(html, ref inList); html.AppendLine("<pre><code>"); inCodeBlock = true; }
                    continue;
                }
                if (inCodeBlock) { html.AppendLine(System.Net.WebUtility.HtmlEncode(line)); continue; }

                if (line.StartsWith("# ")) { CloseTable(html, ref inTable); CloseList(html, ref inList); html.AppendLine($"<h1>{Inline(line.Substring(2))}</h1>"); continue; }
                if (line.StartsWith("## ")) { CloseTable(html, ref inTable); CloseList(html, ref inList); html.AppendLine($"<h2>{Inline(line.Substring(3))}</h2>"); continue; }
                if (line.StartsWith("### ")) { CloseTable(html, ref inTable); CloseList(html, ref inList); html.AppendLine($"<h3>{Inline(line.Substring(4))}</h3>"); continue; }

                if (line.Trim() == "---") { CloseTable(html, ref inTable); CloseList(html, ref inList); html.AppendLine("<hr/>"); continue; }

                if (line.TrimStart().StartsWith("|"))
                {
                    CloseList(html, ref inList);
                    var cells = line.Trim().Trim('|').Split('|');
                    var isSeparatorRow = System.Linq.Enumerable.All(cells, c => Regex.IsMatch(c.Trim(), @"^:?-+:?$"));
                    if (isSeparatorRow) continue;

                    if (!inTable) { html.AppendLine("<table class=\"doc-table\">"); inTable = true; tableHeaderRowDone = false; }
                    var tag = tableHeaderRowDone ? "td" : "th";
                    html.Append("<tr>");
                    foreach (var cell in cells) html.Append($"<{tag}>{Inline(cell.Trim())}</{tag}>");
                    html.AppendLine("</tr>");
                    tableHeaderRowDone = true;
                    continue;
                }
                CloseTable(html, ref inTable);

                if (Regex.IsMatch(line, @"^\s*\d+\.\s") || line.TrimStart().StartsWith("- ") || line.TrimStart().StartsWith("* "))
                {
                    if (!inList) { html.AppendLine("<ul>"); inList = true; }
                    var text = Regex.Replace(line.TrimStart(), @"^(\d+\.|-|\*)\s", "");
                    html.AppendLine($"<li>{Inline(text)}</li>");
                    continue;
                }
                CloseList(html, ref inList);

                if (string.IsNullOrWhiteSpace(line)) { html.AppendLine(); continue; }

                html.AppendLine($"<p>{Inline(line)}</p>");
            }

            CloseTable(html, ref inTable);
            CloseList(html, ref inList);
            return html.ToString();
        }

        private static void CloseTable(StringBuilder html, ref bool inTable)
        {
            if (inTable) { html.AppendLine("</table>"); inTable = false; }
        }

        private static void CloseList(StringBuilder html, ref bool inList)
        {
            if (inList) { html.AppendLine("</ul>"); inList = false; }
        }

        private static string Inline(string text)
        {
            text = System.Net.WebUtility.HtmlEncode(text);
            text = Regex.Replace(text, @"\*\*(.+?)\*\*", "<strong>$1</strong>");
            text = Regex.Replace(text, @"`([^`]+)`", "<code>$1</code>");
            return text;
        }
    }
}
