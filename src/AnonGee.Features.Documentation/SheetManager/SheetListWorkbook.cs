using AnonGee.Core.Sheets;
using AnonGee.Excel;

namespace AnonGee.Features.Documentation.SheetManager;

/// <summary><see cref="ISheetListWorkbook"/> on the shared Excel layer (ClosedXML; Excel itself is not needed).</summary>
public sealed class SheetListWorkbook : ISheetListWorkbook
{
    /// <summary>Name of the worksheet written on export.</summary>
    public const string WorksheetName = "Sheets";

    /// <inheritdoc />
    public IReadOnlyList<string> SheetNames(string path) => WorkbookReader.SheetNames(path);

    /// <inheritdoc />
    public SheetList Read(string path, string? worksheet) =>
        SheetListFormat.Read(WorkbookReader.ReadTable(path, worksheet, SheetListFormat.Columns));

    /// <inheritdoc />
    public void Write(string path, SheetCatalog catalog)
    {
        var (headers, rows) = SheetListFormat.Export(catalog);

        // Cells stay text, so sheet numbers like "001" keep their zeros in Excel.
        WorkbookWriter.Write(path,
        [
            new SheetTable(WorksheetName, headers, rows.Select(r => (IReadOnlyList<object?>)r.Cast<object?>().ToList()).ToList()),
        ]);
    }
}
