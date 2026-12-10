using ClosedXML.Excel;

namespace AnonGee.Excel;

/// <summary>
/// A sheet laid out like a printed report: one or more title rows, a column-header row, then
/// the body. Used for schedule exports, where the layout comes from Revit and is kept as is.
/// </summary>
/// <param name="Name">Sheet name; cleaned and made unique by the writer.</param>
/// <param name="Rows">Every row, title rows first. Numbers stay numbers; null and "" leave the cell empty.</param>
/// <param name="HeaderRow">1-based row holding the column headers. Rows above it form the title band.</param>
public sealed record BandedSheet(string Name, IReadOnlyList<IReadOnlyList<object?>> Rows, int HeaderRow)
{
    /// <summary>Shade every other body row. Default on.</summary>
    public bool Zebra { get; init; } = true;

    /// <summary>Column widths in Excel character units, by 0-based column; missing ones are left at Excel's default.</summary>
    public IReadOnlyList<double> ColumnWidths { get; init; } = [];
}

/// <summary>
/// Writes <see cref="BandedSheet"/>s in the AnonGee brand style (Brand Guidelines §16.1):
/// charcoal title band, vivid-red header row, silver borders, optional zebra rows,
/// right-aligned numbers with Indian digit grouping, landscape, one page wide.
/// </summary>
public static class BandedWorkbookWriter
{
    private static readonly XLColor VividRed = XLColor.FromHtml("#E02020");
    private static readonly XLColor Charcoal = XLColor.FromHtml("#141414");
    private static readonly XLColor Silver = XLColor.FromHtml("#C0C8D8");
    private static readonly XLColor White = XLColor.FromHtml("#FFFFFF");
    private static readonly XLColor OffWhite = XLColor.FromHtml("#F4F4F6");

    /// <summary>
    /// Brand typeface. Excel stores one font name per cell with no fallback, so machines that open
    /// the file need JetBrains Mono installed; Excel substitutes its own choice otherwise.
    /// </summary>
    public const string FontName = "JetBrains Mono";

    /// <summary>Indian digit grouping for whole numbers: 1,00,000.</summary>
    public const string IntegerFormat = "#,##,##0";

    /// <summary>Indian digit grouping with three decimals: 1,00,000.000.</summary>
    public const string DecimalFormat = "#,##,##0.000";

    private const double TitleFontSize = 13;
    private const double HeaderFontSize = 10;
    private const double BodyFontSize = 10;
    private const double MinRowHeight = 20;
    private const double TitleRowHeight = 24;
    private const double HeaderRowHeight = 30;

    /// <summary>Writes <paramref name="sheets"/> to <paramref name="path"/>, replacing any existing file.</summary>
    /// <exception cref="IOException">The file is open in Excel or the folder is not writable.</exception>
    public static void Write(string path, IEnumerable<BandedSheet> sheets)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(sheets);

        using var workbook = new XLWorkbook();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in sheets)
        {
            if (sheet.Rows.Count == 0)
            {
                continue;
            }

            WriteSheet(workbook.Worksheets.Add(WorkbookWriter.UniqueSheetName(sheet.Name, used)), sheet);
        }

        if (workbook.Worksheets.Count == 0)
        {
            workbook.Worksheets.Add("Sheet1");
        }

        workbook.SaveAs(path);
    }

    private static void WriteSheet(IXLWorksheet ws, BandedSheet sheet)
    {
        var rows = sheet.Rows;
        var rowCount = rows.Count;
        var colCount = Math.Max(1, rows.Max(r => r.Count));
        var header = Math.Clamp(sheet.HeaderRow, 1, rowCount);

        for (var r = 0; r < rowCount; r++)
        {
            for (var c = 0; c < colCount; c++)
            {
                var value = c < rows[r].Count ? rows[r][c] : null;
                ws.Cell(r + 1, c + 1).Value = value is string { Length: 0 } ? Blank.Value : WorkbookWriter.ToCellValue(value);
            }
        }

        // Title band: every row above the column headers.
        if (header > 1)
        {
            var title = ws.Range(1, 1, header - 1, colCount).Style;
            title.Fill.SetBackgroundColor(Charcoal);
            title.Font.SetFontName(FontName).Font.SetFontSize(TitleFontSize).Font.SetBold().Font.SetFontColor(White);
            title.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center).Alignment.SetWrapText();
            Borders(title);
            if (colCount > 1)
            {
                ws.Range(1, 1, 1, colCount).Merge();
            }
        }

        var headerStyle = ws.Range(header, 1, header, colCount).Style;
        headerStyle.Fill.SetBackgroundColor(VividRed);
        headerStyle.Font.SetFontName(FontName).Font.SetFontSize(HeaderFontSize).Font.SetBold().Font.SetFontColor(White);
        headerStyle.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center).Alignment.SetWrapText();
        Borders(headerStyle);

        for (var r = header + 1; r <= rowCount; r++)
        {
            var shaded = sheet.Zebra && (r - header) % 2 == 0;
            for (var c = 1; c <= colCount; c++)
            {
                var cell = ws.Cell(r, c);
                var style = cell.Style;
                style.Font.SetFontName(FontName).Font.SetFontSize(BodyFontSize).Font.SetFontColor(Charcoal);
                style.Fill.SetBackgroundColor(shaded ? OffWhite : White);
                style.Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                Borders(style);
                var value = c - 1 < rows[r - 1].Count ? rows[r - 1][c - 1] : null;
                if (value is int or long or short)
                {
                    style.NumberFormat.SetFormat(IntegerFormat);
                    style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
                }
                else if (value is double or float or decimal)
                {
                    style.NumberFormat.SetFormat(DecimalFormat);
                    style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
                }
                else
                {
                    style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);
                }
            }

            ws.Row(r).Height = MinRowHeight;
        }

        ws.Row(1).Height = TitleRowHeight;
        if (header == 3)
        {
            ws.Row(2).Height = MinRowHeight;
        }

        ws.Row(header).Height = Math.Max(HeaderRowHeight, MinRowHeight);

        for (var c = 0; c < Math.Min(colCount, sheet.ColumnWidths.Count); c++)
        {
            ws.Column(c + 1).Width = sheet.ColumnWidths[c];
        }

        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0); // All columns on one page wide, as many pages tall as needed.
        ws.SheetView.FreezeRows(header);
    }

    private static void Borders(IXLStyle style) =>
        style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(Silver)
            .Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorderColor(Silver);
}
