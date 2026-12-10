using System.Globalization;
using AnonGee.Core.Tables;
using ClosedXML.Excel;

namespace AnonGee.Excel;

/// <summary>Reads .xlsx/.xlsm sheets as text grids, for tools that import schedules from Excel.</summary>
public static class WorkbookReader
{
    /// <summary>Names of the sheets in <paramref name="path"/>, in workbook order.</summary>
    public static IReadOnlyList<string> SheetNames(string path)
    {
        using var workbook = Open(path);
        return workbook.Worksheets.Select(s => s.Name).ToList();
    }

    /// <summary>
    /// Every sheet as rows of cell text, trimmed. Empty trailing rows and columns are dropped.
    /// Numbers use the invariant culture ("1200.5"); formulas give their cached result.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> ReadAll(string path)
    {
        using var workbook = Open(path);
        var result = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in workbook.Worksheets)
        {
            result[sheet.Name] = ReadSheet(sheet);
        }

        return result;
    }

    /// <summary>One sheet as rows of cell text, or null when there is no sheet of that name.</summary>
    public static IReadOnlyList<IReadOnlyList<string>>? Read(string path, string sheetName)
    {
        using var workbook = Open(path);
        return workbook.Worksheets.TryGetWorksheet(sheetName, out var sheet) ? ReadSheet(sheet) : null;
    }

    /// <summary>
    /// One sheet read by column name: the header row is found near the top and each row's
    /// cells are looked up by <see cref="TableColumn.Key"/>. See <see cref="HeaderedTable"/>.
    /// </summary>
    /// <param name="path">The .xlsx or .xlsm file.</param>
    /// <param name="sheetName">Sheet to read; null reads the first sheet.</param>
    /// <param name="columns">The columns the tool understands; other headers come back as extra columns.</param>
    /// <exception cref="TableFormatException">The sheet has no header row with the required columns.</exception>
    /// <exception cref="ArgumentException">The workbook has no sheet named <paramref name="sheetName"/>.</exception>
    public static HeaderedTable ReadTable(string path, string? sheetName, IReadOnlyList<TableColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        using var workbook = Open(path);
        IXLWorksheet? sheet;
        if (sheetName is null)
        {
            sheet = workbook.Worksheets.FirstOrDefault();
        }
        else if (!workbook.Worksheets.TryGetWorksheet(sheetName, out sheet))
        {
            sheet = null;
        }

        if (sheet is null)
        {
            throw new ArgumentException($"The workbook has no sheet named \"{sheetName}\".", nameof(sheetName));
        }

        return HeaderedTable.Parse(ReadSheet(sheet), columns);
    }

    private static XLWorkbook Open(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var extension = Path.GetExtension(path);
        if (extension.Equals(".xls", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException("Legacy .xls workbooks cannot be read. Save the file as .xlsx or .xlsm in Excel and try again.");
        }

        // FileShare.ReadWrite so a workbook that is open in Excel can still be read. The file is
        // copied to memory and closed at once: XLWorkbook does not dispose a stream it is given,
        // so reading straight from the FileStream kept the file locked.
        var buffer = new MemoryStream();
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            file.CopyTo(buffer);
        }

        buffer.Position = 0;
        return new XLWorkbook(buffer);
    }

    private static List<IReadOnlyList<string>> ReadSheet(IXLWorksheet sheet)
    {
        var range = sheet.RangeUsed(XLCellsUsedOptions.Contents);
        var rows = new List<IReadOnlyList<string>>();
        if (range is null)
        {
            return rows;
        }

        var lastRow = range.LastRow().RowNumber();
        var lastColumn = range.LastColumn().ColumnNumber();
        for (var r = 1; r <= lastRow; r++)
        {
            var cells = new string[lastColumn];
            for (var c = 1; c <= lastColumn; c++)
            {
                cells[c - 1] = CellText(sheet.Cell(r, c));
            }

            rows.Add(cells);
        }

        return rows;
    }

    private static string CellText(IXLCell cell)
    {
        var value = cell.CachedValue;
        return value.Type switch
        {
            XLDataType.Blank => string.Empty,
            XLDataType.Number => value.GetNumber().ToString("R", CultureInfo.InvariantCulture),
            XLDataType.Boolean => value.GetBoolean() ? "TRUE" : "FALSE",
            XLDataType.DateTime => value.GetDateTime().ToString("s", CultureInfo.InvariantCulture),
            XLDataType.Error => string.Empty,
            _ => value.ToString(CultureInfo.InvariantCulture).Trim(),
        };
    }
}
