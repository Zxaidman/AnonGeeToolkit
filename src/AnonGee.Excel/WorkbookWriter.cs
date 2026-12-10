using ClosedXML.Excel;

namespace AnonGee.Excel;

/// <summary>Writes tables to a new .xlsx with the AnonGee house style: bold shaded header, frozen, filtered, fitted.</summary>
public static class WorkbookWriter
{
    /// <summary>Header fill (AnonGee charcoal).</summary>
    private static readonly XLColor HeaderFill = XLColor.FromHtml("#1F2328");

    /// <summary>Widest a column is auto-fitted to, in characters.</summary>
    private const double MaxColumnWidth = 60;

    /// <summary>Writes <paramref name="sheets"/> to <paramref name="path"/>, replacing any existing file.</summary>
    /// <exception cref="IOException">The file is open in Excel or the folder is not writable.</exception>
    public static void Write(string path, IEnumerable<SheetTable> sheets)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(sheets);

        using var workbook = new XLWorkbook();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in sheets)
        {
            WriteSheet(workbook.Worksheets.Add(UniqueSheetName(table.Name, used)), table);
        }

        if (workbook.Worksheets.Count == 0)
        {
            workbook.Worksheets.Add("Sheet1");
        }

        workbook.SaveAs(path);
    }

    /// <summary>Makes a valid, unique Excel sheet name: no <c>[]:*?/\</c>, at most 31 characters.</summary>
    public static string UniqueSheetName(string name, ISet<string> used)
    {
        ArgumentNullException.ThrowIfNull(used);
        var clean = new string((name ?? string.Empty).Select(c => "[]:*?/\\".Contains(c, StringComparison.Ordinal) ? '_' : c).ToArray()).Trim('\'', ' ');
        if (clean.Length == 0)
        {
            clean = "Sheet";
        }

        clean = clean.Length > 31 ? clean[..31] : clean;
        var candidate = clean;
        for (var n = 2; !used.Add(candidate); n++)
        {
            var suffix = $" ({n})";
            candidate = (clean.Length + suffix.Length > 31 ? clean[..(31 - suffix.Length)] : clean) + suffix;
        }

        return candidate;
    }

    private static void WriteSheet(IXLWorksheet sheet, SheetTable table)
    {
        var headerRow = 1;
        if (!string.IsNullOrEmpty(table.Title))
        {
            sheet.Cell(1, 1).Value = table.Title;
            sheet.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
            headerRow = 3;
        }

        for (var c = 0; c < table.Headers.Count; c++)
        {
            var cell = sheet.Cell(headerRow, c + 1);
            cell.Value = table.Headers[c];
            cell.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(HeaderFill);
        }

        for (var r = 0; r < table.Rows.Count; r++)
        {
            var row = table.Rows[r];
            for (var c = 0; c < row.Count; c++)
            {
                sheet.Cell(headerRow + 1 + r, c + 1).Value = ToCellValue(row[c]);
            }
        }

        var columns = Math.Max(table.Headers.Count, table.Rows.Count == 0 ? 0 : table.Rows.Max(r => r.Count));
        if (columns == 0)
        {
            return;
        }

        if (table.AutoFilter && table.Headers.Count > 0)
        {
            sheet.Range(headerRow, 1, headerRow + table.Rows.Count, table.Headers.Count).SetAutoFilter();
        }

        if (table.FreezeHeader)
        {
            sheet.SheetView.FreezeRows(headerRow);
        }

        sheet.Columns(1, columns).AdjustToContents();
        foreach (var column in sheet.Columns(1, columns))
        {
            if (column.Width > MaxColumnWidth)
            {
                column.Width = MaxColumnWidth;
            }
        }
    }

    /// <summary>Maps .NET values to Excel cell values; numbers stay numeric so Excel can sum them.</summary>
    internal static XLCellValue ToCellValue(object? value) => value switch
    {
        null => Blank.Value,
        string s => s,
        bool b => b,
        DateTime d => d,
        TimeSpan t => t,
        double d => double.IsFinite(d) ? d : d.ToString(System.Globalization.CultureInfo.InvariantCulture),
        float f => (double)f,
        decimal m => (double)m,
        int i => i,
        long l => l,
        short s => s,
        _ => value.ToString() ?? string.Empty,
    };
}
