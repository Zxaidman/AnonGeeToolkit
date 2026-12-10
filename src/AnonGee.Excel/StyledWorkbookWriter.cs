using ClosedXML.Excel;

namespace AnonGee.Excel;

/// <summary>Writes <see cref="StyledSheet"/>s to a new .xlsx.</summary>
public static class StyledWorkbookWriter
{
    /// <summary>Writes <paramref name="sheets"/> to <paramref name="path"/>, replacing any existing file.</summary>
    /// <exception cref="IOException">The file is open in Excel or the folder is not writable.</exception>
    public static void Write(string path, IEnumerable<StyledSheet> sheets)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(sheets);

        using var workbook = new XLWorkbook();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in sheets)
        {
            WriteSheet(workbook.Worksheets.Add(WorkbookWriter.UniqueSheetName(sheet.Name, used)), sheet);
        }

        if (workbook.Worksheets.Count == 0)
        {
            workbook.Worksheets.Add("Sheet1");
        }

        workbook.SaveAs(path);
    }

    private static void WriteSheet(IXLWorksheet target, StyledSheet sheet)
    {
        foreach (var ((row, column), cell) in sheet.Cells)
        {
            var xl = target.Cell(row, column);
            if (cell.Formula is { } formula)
            {
                xl.FormulaA1 = formula.StartsWith('=') ? formula[1..] : formula;
            }
            else
            {
                xl.Value = WorkbookWriter.ToCellValue(cell.Value);
            }

            Apply(xl.Style, cell.Style);
        }

        foreach (var (r1, c1, r2, c2) in sheet.Merges)
        {
            target.Range(r1, c1, r2, c2).Merge();
        }

        foreach (var (column, width) in sheet.MeasuredWidths())
        {
            target.Column(column).Width = width;
        }

        foreach (var (column, width) in sheet.ColumnWidths)
        {
            target.Column(column).Width = width;
        }

        if (sheet.DefaultRowHeight is { } height)
        {
            for (var r = 1; r <= sheet.LastRow; r++)
            {
                target.Row(r).Height = height;
            }
        }

        foreach (var (row, rowHeight) in sheet.RowHeights)
        {
            target.Row(row).Height = rowHeight;
        }

        if (sheet.FreezeRows > 0)
        {
            target.SheetView.FreezeRows(sheet.FreezeRows);
        }
    }

    private static void Apply(IXLStyle style, CellStyle s)
    {
        style.Font.FontName = "Calibri";
        style.Font.FontSize = s.FontSize;
        style.Font.Bold = s.Bold;
        style.Font.Italic = s.Italic;
        if (s.FontColor is not null)
        {
            style.Font.FontColor = Color(s.FontColor);
        }

        if (s.Fill is not null)
        {
            style.Fill.BackgroundColor = Color(s.Fill);
        }

        style.Alignment.Horizontal = s.Align switch
        {
            CellAlign.Center => XLAlignmentHorizontalValues.Center,
            CellAlign.Right => XLAlignmentHorizontalValues.Right,
            _ => XLAlignmentHorizontalValues.Left,
        };
        style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        style.Alignment.WrapText = s.Wrap;

        if (s.NumberFormat is not null)
        {
            style.NumberFormat.Format = s.NumberFormat;
        }

        if (s.Border != CellBorder.None)
        {
            var line = s.Border == CellBorder.Medium ? XLBorderStyleValues.Medium : XLBorderStyleValues.Thin;
            style.Border.OutsideBorder = line;
            if (s.BorderColor is not null)
            {
                style.Border.OutsideBorderColor = Color(s.BorderColor);
            }
        }
    }

    private static XLColor Color(string hex) => XLColor.FromHtml(hex.StartsWith('#') ? hex : "#" + hex);
}
