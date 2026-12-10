using System.Globalization;
using AnonGee.Core.Tables;
using AnonGee.Core.Text;

namespace AnonGee.Core.Sheets;

/// <summary>One sheet as a row of the sheet list workbook.</summary>
/// <param name="SourceRow">Row number in the workbook (1-based), for messages.</param>
/// <param name="Number">Sheet number: the key that matches a row to a sheet in the model.</param>
/// <param name="Name">Sheet name.</param>
/// <param name="TitleBlock">Title block as "Family : Type", a type name or a family name; empty uses the default.</param>
/// <param name="Views">Views to place, by name or "View type: name".</param>
/// <param name="Parameters">Every other column: parameter name and value, in column order. Blank values mean "leave as is".</param>
public sealed record SheetRow(
    int SourceRow,
    string Number,
    string Name,
    string TitleBlock,
    IReadOnlyList<string> Views,
    IReadOnlyList<KeyValuePair<string, string>> Parameters);

/// <summary>The sheet list read from a workbook: rows, plus what the reader ignored.</summary>
/// <param name="Rows">One per non-blank data row.</param>
/// <param name="Warnings">Ignored columns and similar notes for the user.</param>
/// <param name="ParameterColumns">Headers read as parameter names, in column order.</param>
public sealed record SheetList(IReadOnlyList<SheetRow> Rows, IReadOnlyList<string> Warnings, IReadOnlyList<string> ParameterColumns);

/// <summary>
/// The sheet list workbook format, shared by import and export so a round trip is lossless:
/// Sheet Number, Sheet Name, Title Block, Views, then one column per parameter.
/// </summary>
public static class SheetListFormat
{
    /// <summary>Column key of the sheet number.</summary>
    public const string Number = "Sheet Number";

    /// <summary>Column key of the sheet name.</summary>
    public const string Name = "Sheet Name";

    /// <summary>Column key of the title block.</summary>
    public const string TitleBlock = "Title Block";

    /// <summary>Column key of the views to place.</summary>
    public const string Views = "Views";

    /// <summary>Separator written between view names on export. Import also accepts new lines.</summary>
    public const string ViewSeparator = "; ";

    /// <summary>The columns the reader understands; any other header is a parameter name.</summary>
    public static IReadOnlyList<TableColumn> Columns { get; } =
    [
        TableColumn.RequiredColumn(Number, "Number", "Sheet No", "Sheet No.", "No", "Drawing Number", "Drawing No"),
        TableColumn.RequiredColumn(Name, "Name", "Sheet Title", "Title", "Drawing Name", "Drawing Title"),
        TableColumn.OptionalColumn(TitleBlock, "Titleblock", "Title Block Type", "Border"),
        TableColumn.OptionalColumn(Views, "View", "View Names", "Placed Views", "Viewports"),
    ];

    /// <summary>The header row written on export, before the parameter columns.</summary>
    public static IReadOnlyList<string> FixedHeaders { get; } = [Number, Name, TitleBlock, Views];

    /// <summary>Turns a parsed table into sheet rows.</summary>
    public static SheetList Read(HeaderedTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var rows = table.Rows
            .Select(r => new SheetRow(
                r.SourceRow,
                r[Number],
                r[Name],
                r[TitleBlock],
                SplitViews(r[Views]),
                r.Extra))
            .ToList();
        return new SheetList(rows, table.Warnings, table.ExtraHeaders);
    }

    /// <summary>Splits a Views cell on ";" and line breaks. Commas are kept: view names may contain them.</summary>
    public static IReadOnlyList<string> SplitViews(string? cell) =>
        string.IsNullOrWhiteSpace(cell)
            ? []
            : cell.Split([';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

    /// <summary>The Views cell for export.</summary>
    public static string JoinViews(IEnumerable<string> views) => string.Join(ViewSeparator, views);

    /// <summary>
    /// The model's sheets as a sheet list (header row, then one row per sheet in natural number
    /// order) that <see cref="Read"/> reads back to "unchanged": the fixed columns, then every
    /// parameter that has a value on at least one sheet.
    /// </summary>
    public static (IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows) Export(SheetCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var parameters = catalog.ParameterNames
            .Where(p => !IsFixedColumn(p) && catalog.Sheets.Any(s => !string.IsNullOrWhiteSpace(s.Values.GetValueOrDefault(p))))
            .Order(NaturalComparer.Instance)
            .ToList();
        var titleBlocks = catalog.TitleBlocks.ToDictionary(t => t.Id, t => t.DisplayName);

        var rows = catalog.Sheets
            .OrderBy(s => s.Number, NaturalComparer.Instance)
            .Select(sheet => (IReadOnlyList<string>)
            [
                sheet.Number,
                sheet.Name,
                sheet.TitleBlockTypeId is long id ? titleBlocks.GetValueOrDefault(id, string.Empty) : string.Empty,
                JoinViews(sheet.ViewIds.Select(catalog.ViewById).OfType<PlaceableView>().Select(catalog.WrittenName)),
                .. parameters.Select(p => sheet.Values.GetValueOrDefault(p, string.Empty)),
            ])
            .ToList();

        return ([.. FixedHeaders, .. parameters], rows);
    }

    /// <summary>True for a parameter name that is one of the fixed columns ("Sheet Number"), never written as a value.</summary>
    public static bool IsFixedColumn(string parameterName) =>
        Columns.Any(c => c.Names.Any(n => HeaderedTable.Normalize(n) == HeaderedTable.Normalize(parameterName)));

    /// <summary>"row 12" for messages.</summary>
    public static string RowLabel(int sourceRow) => string.Create(CultureInfo.InvariantCulture, $"row {sourceRow}");
}
