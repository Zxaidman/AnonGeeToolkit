using System.Globalization;
using System.Net;
using System.Text;

namespace AnonGee.Core.Reports;

/// <summary>
/// Writes a <see cref="ReportDocument"/> as one self-contained HTML file: inline CSS, no
/// scripts, no external fonts or images, so it opens offline, in e-mail previews and in
/// locked-down browsers, and prints cleanly on A4 or Letter.
/// </summary>
/// <remarks>
/// <para>
/// Every piece of model text (names, descriptions) is HTML-encoded; a family called
/// <c>&lt;script&gt;</c> is shown, never run. Numbers are formatted with the invariant culture
/// so a report reads the same on every machine.
/// </para>
/// <para>
/// The look follows the AnonGee brand (charcoal header, vivid-red rule, status colours from the
/// brand guidelines) and switches to a dark palette when the reader's system asks for one.
/// </para>
/// </remarks>
public static class HtmlReportWriter
{
    /// <summary>The report as an HTML string.</summary>
    public static string Render(ReportDocument report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var html = new StringBuilder(16 * 1024);
        html.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
            .Append("<meta name=\"generator\" content=\"").Append(Encode(report.Generator)).Append("\">\n")
            .Append("<title>").Append(Encode(report.Title)).Append(" · ").Append(Encode(report.Subtitle)).Append("</title>\n")
            .Append("<style>").Append(Css).Append("</style>\n</head>\n<body>\n");

        html.Append("<header><h1>").Append(Encode(report.Title)).Append("</h1>")
            .Append("<p class=\"sub\">").Append(Encode(report.Subtitle)).Append("</p>")
            .Append("<p class=\"meta\">Read ").Append(Encode(report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)))
            .Append("</p></header>\n<main>\n");

        if (report.Facts.Count > 0)
        {
            html.Append("<section class=\"facts\">\n");
            foreach (var fact in report.Facts)
            {
                html.Append("<div class=\"fact ").Append(StatusClass(fact.Status)).Append("\">")
                    .Append("<div class=\"label\">").Append(Encode(fact.Label)).Append("</div>")
                    .Append("<div class=\"value\">").Append(Encode(fact.Value)).Append("</div>");
                if (!string.IsNullOrWhiteSpace(fact.Note))
                {
                    html.Append("<div class=\"note\">").Append(Encode(fact.Note)).Append("</div>");
                }

                html.Append("</div>\n");
            }

            html.Append("</section>\n");
        }

        if (report.Tables.Count > 1)
        {
            html.Append("<nav><ul>");
            for (var i = 0; i < report.Tables.Count; i++)
            {
                var table = report.Tables[i];
                html.Append("<li><a href=\"#t").Append(i + 1).Append("\">").Append(Encode(table.Name))
                    .Append(" <span>").Append(table.Rows.Count.ToString("#,##0", CultureInfo.InvariantCulture)).Append("</span></a></li>");
            }

            html.Append("</ul></nav>\n");
        }

        for (var i = 0; i < report.Tables.Count; i++)
        {
            AppendTable(html, report.Tables[i], i + 1);
        }

        html.Append("</main>\n<footer>").Append(Encode(report.Generator)).Append("</footer>\n</body>\n</html>\n");
        return html.ToString();
    }

    /// <summary>Writes the report to <paramref name="path"/> as UTF-8, replacing any existing file.</summary>
    /// <exception cref="IOException">The folder is not writable or the file is locked.</exception>
    public static void Write(string path, ReportDocument report)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        File.WriteAllText(path, Render(report), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>How a value is shown in a cell: numbers grouped with the invariant culture, booleans as Yes / No.</summary>
    public static string FormatValue(object? value) => value switch
    {
        null => string.Empty,
        string s => s,
        bool b => b ? "Yes" : "No",
        int n => n.ToString("#,##0", CultureInfo.InvariantCulture),
        long n => n.ToString("#,##0", CultureInfo.InvariantCulture),
        double d when !double.IsFinite(d) => d.ToString(CultureInfo.InvariantCulture),
        double d => d.ToString("#,##0.##", CultureInfo.InvariantCulture),
        float f => ((double)f).ToString("#,##0.##", CultureInfo.InvariantCulture),
        decimal m => m.ToString("#,##0.##", CultureInfo.InvariantCulture),
        DateTime t => t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private static void AppendTable(StringBuilder html, ReportTable table, int index)
    {
        html.Append("<section class=\"table\" id=\"t").Append(index).Append("\">\n<h2>").Append(Encode(table.Name))
            .Append(" <span class=\"count\">").Append(table.Rows.Count.ToString("#,##0", CultureInfo.InvariantCulture)).Append("</span></h2>\n");
        if (!string.IsNullOrWhiteSpace(table.Description))
        {
            html.Append("<p class=\"desc\">").Append(Encode(table.Description)).Append("</p>\n");
        }

        if (table.Rows.Count == 0)
        {
            html.Append("<p class=\"empty\">").Append(Encode(table.EmptyText)).Append("</p>\n</section>\n");
            return;
        }

        // A column is numeric (right-aligned) when every non-empty value in it is a number.
        var columns = Math.Max(table.Headers.Count, table.Rows.Max(r => r.Count));
        var numeric = new bool[columns];
        for (var c = 0; c < columns; c++)
        {
            var values = table.Rows.Select(r => c < r.Count ? r[c] : null).Where(v => v is not null).ToList();
            numeric[c] = values.Count > 0 && values.All(IsNumber);
        }

        html.Append("<table>\n<thead><tr>");
        for (var c = 0; c < columns; c++)
        {
            html.Append(numeric[c] ? "<th class=\"n\">" : "<th>").Append(Encode(c < table.Headers.Count ? table.Headers[c] : string.Empty)).Append("</th>");
        }

        html.Append("</tr></thead>\n<tbody>\n");
        foreach (var row in table.Rows)
        {
            html.Append("<tr>");
            for (var c = 0; c < columns; c++)
            {
                html.Append(numeric[c] ? "<td class=\"n\">" : "<td>").Append(Encode(FormatValue(c < row.Count ? row[c] : null))).Append("</td>");
            }

            html.Append("</tr>\n");
        }

        html.Append("</tbody>\n</table>\n</section>\n");
    }

    private static bool IsNumber(object? value) => value is int or long or double or float or decimal or short;

    private static string StatusClass(ReportStatus status) => status switch
    {
        ReportStatus.Good => "good",
        ReportStatus.Watch => "watch",
        ReportStatus.Poor => "poor",
        _ => "none",
    };

    private static string Encode(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);

    // Brand colours: AnonGee_BIM_Tools_Brand_Guidelines.md (Vivid Red #E02020, Charcoal #141414,
    // Success #16A34A, Caution #D97706, Error #DC2626). System fonts only, so nothing is fetched.
    private const string Css =
        ":root{--bg:#F4F4F6;--surface:#FFFFFF;--text:#141414;--muted:#6B7280;--border:#E2E4EA;--head:#141414;--accent:#E02020;"
        + "--good:#16A34A;--watch:#D97706;--poor:#DC2626;--zebra:#F8F8FA}"
        + "@media (prefers-color-scheme:dark){:root{--bg:#2E3440;--surface:#3B4453;--text:#E6E9EF;--muted:#AAB2C0;--border:#4C566A;"
        + "--head:#232831;--zebra:#414A5A;--good:#4ADE80;--watch:#FBBF24;--poor:#F87171}}"
        + "*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);"
        + "font:13px/1.45 'Segoe UI',system-ui,-apple-system,Roboto,Arial,sans-serif}"
        + "header{background:var(--head);color:#fff;padding:20px 28px;border-bottom:4px solid var(--accent)}"
        + "h1{margin:0;font-size:22px;font-weight:600}.sub{margin:4px 0 0;font-size:14px;opacity:.9}.meta{margin:2px 0 0;font-size:12px;opacity:.7}"
        + "main{padding:20px 28px;max-width:1400px}"
        + ".facts{display:grid;grid-template-columns:repeat(auto-fill,minmax(170px,1fr));gap:10px;margin-bottom:18px}"
        + ".fact{background:var(--surface);border:1px solid var(--border);border-left:4px solid var(--border);border-radius:4px;padding:10px 12px}"
        + ".fact.good{border-left-color:var(--good)}.fact.watch{border-left-color:var(--watch)}.fact.poor{border-left-color:var(--poor)}"
        + ".fact .label{color:var(--muted);font-size:12px}.fact .value{font-size:20px;font-weight:600;font-variant-numeric:tabular-nums}"
        + ".fact .note{color:var(--muted);font-size:11px;margin-top:2px}"
        + "nav ul{list-style:none;padding:0;margin:0 0 16px;display:flex;flex-wrap:wrap;gap:6px}"
        + "nav a{display:inline-block;padding:4px 10px;border:1px solid var(--border);border-radius:12px;background:var(--surface);color:var(--text);text-decoration:none}"
        + "nav a span{color:var(--muted)}"
        + ".table{margin:0 0 22px}h2{font-size:16px;font-weight:600;margin:0 0 4px}h2 .count{color:var(--muted);font-weight:400;font-size:13px}"
        + ".desc{margin:0 0 8px;color:var(--muted)}.empty{margin:0;padding:10px 12px;background:var(--surface);border:1px solid var(--border);border-radius:4px;color:var(--muted)}"
        + "table{border-collapse:collapse;width:100%;background:var(--surface);border:1px solid var(--border)}"
        + "th,td{padding:5px 10px;border-bottom:1px solid var(--border);text-align:left;vertical-align:top}"
        + "th{position:sticky;top:0;background:var(--head);color:#fff;font-weight:600}"
        + "tbody tr:nth-child(even){background:var(--zebra)}.n{text-align:right;font-variant-numeric:tabular-nums;white-space:nowrap}"
        + "footer{padding:12px 28px 24px;color:var(--muted);font-size:11px}"
        + "@media print{body{background:#fff}header{background:#141414;-webkit-print-color-adjust:exact;print-color-adjust:exact}"
        + "nav{display:none}th{position:static}tr{break-inside:avoid}}";
}
