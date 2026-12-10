using AnonGee.Core.ParameterSync;
using ClosedXML.Excel;

namespace AnonGee.Excel.Tests;

/// <summary>Parameter Sync's layout through a real .xlsx: what Excel stores is what import reads.</summary>
public sealed class SyncWorkbookRoundTripTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"anongee-sync-{Guid.NewGuid():N}.xlsx");

    private static readonly SyncColumn[] Columns =
    [
        new("Comments", false, SyncValueKind.Text, false),
        new("Width", true, SyncValueKind.Number, false, "mm", "autodesk.unit.unit:millimeters-1.0.1"),
        new("Area", false, SyncValueKind.Number, true, "m²", "autodesk.unit.unit:squareMeters-1.0.1"),
    ];

    private static SyncTable Table() => new(new SyncSource(SyncSourceKind.Schedule, 42, "Wall Schedule: Level 1"), "Tower A", Columns,
    [
        new("uid-1", 101, "Walls", "Basic Wall: Generic 200", 900,
            [new("0012", SyncCellState.Editable), new(2999.9999999999995, SyncCellState.Editable), new(12.5, SyncCellState.ReadOnly)]),
    ]);

    private static void Write(string path, SyncTable table) =>
        WorkbookWriter.Write(path, SyncWorkbookLayout.ToSheets(table, DateTime.UtcNow).Select(s =>
            new SheetTable(s.Name, s.Headers, s.Rows) { ReadOnlyColumns = s.ReadOnlyColumns, Hidden = s.Hidden, AutoFilter = !s.Hidden, FreezeHeader = !s.Hidden }));

    [Fact]
    public void Export_then_import_finds_no_change()
    {
        Write(_path, Table());

        var import = SyncWorkbookLayout.Parse(WorkbookReader.ReadAll(_path));
        var plan = SyncDiff.Compare(import, Table());

        Assert.Equal("Wall Schedule_ Level 1", import.SheetName); // Cleaned for Excel; found by its UniqueId column.
        Assert.Equal(["0012", "3000", "12.5"], import.Rows[0].Values); // Text keeps leading zeros; numbers are rounded.
        Assert.Empty(plan.Changes);
    }

    [Fact]
    public void Bookkeeping_sheets_are_hidden_and_read_only_columns_shaded()
    {
        Write(_path, Table());

        using var workbook = new XLWorkbook(_path);
        Assert.Equal(XLWorksheetVisibility.Visible, workbook.Worksheet(1).Visibility);
        Assert.Equal(XLWorksheetVisibility.Hidden, workbook.Worksheet(SyncWorkbookLayout.MetadataSheet).Visibility);
        Assert.Equal(XLWorksheetVisibility.Hidden, workbook.Worksheet(SyncWorkbookLayout.BaselineSheet).Visibility);

        var data = workbook.Worksheet(1);
        Assert.Equal(XLDataType.Number, data.Cell(2, 6).DataType); // Width stays a number.
        Assert.NotEqual(data.Cell(2, 5).Style.Fill.BackgroundColor, data.Cell(2, 1).Style.Fill.BackgroundColor); // Comments white, UniqueId grey.
        Assert.Equal(data.Cell(2, 1).Style.Fill.BackgroundColor, data.Cell(2, 7).Style.Fill.BackgroundColor); // Area grey like the keys.
    }

    [Fact]
    public void A_workbook_of_only_hidden_sheets_keeps_the_first_visible()
    {
        WorkbookWriter.Write(_path, [new SheetTable("Meta", ["a"], [["1"]]) { Hidden = true }]);

        using var workbook = new XLWorkbook(_path);
        Assert.Equal(XLWorksheetVisibility.Visible, workbook.Worksheet(1).Visibility);
    }

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }
}
