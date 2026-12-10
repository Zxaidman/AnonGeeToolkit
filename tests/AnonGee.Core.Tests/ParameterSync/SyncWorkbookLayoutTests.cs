using AnonGee.Core.ParameterSync;
using static AnonGee.Core.Tests.ParameterSync.SyncTestData;

namespace AnonGee.Core.Tests.ParameterSync;

public class SyncWorkbookLayoutTests
{
    private static readonly DateTime Exported = new(2026, 12, 10, 9, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void Writes_an_editable_sheet_and_two_hidden_bookkeeping_sheets()
    {
        var sheets = SyncWorkbookLayout.ToSheets(Table(), Exported);

        Assert.Equal(["Walls", SyncWorkbookLayout.MetadataSheet, SyncWorkbookLayout.BaselineSheet], sheets.Select(s => s.Name));
        Assert.Equal([false, true, true], sheets.Select(s => s.Hidden));
        Assert.Equal(["UniqueId", "ElementId", "Category", "Family and Type", "Comments", "Width (Type) [mm]", "Fire Rated", "Area [m²]"], sheets[0].Headers);
        Assert.Equal([0, 1, 2, 3, 7], sheets[0].ReadOnlyColumns); // Keys and the read-only Area.
        Assert.Equal(200.0, sheets[0].Rows[0][5]); // Numbers stay numbers in Excel.
    }

    [Fact]
    public void Reads_back_what_it_wrote_with_scope_unit_and_baseline()
    {
        var import = SyncWorkbookLayout.Parse(AsRead(SyncWorkbookLayout.ToSheets(Table(), Exported)));

        Assert.Equal(new SyncSource(SyncSourceKind.Category, -2000011, "Walls"), import.Source);
        Assert.Equal("Tower A", import.ModelTitle);
        Assert.Equal(Exported, import.ExportedUtc);
        Assert.Equal(["Comments", "Width", "Fire Rated", "Area"], import.Columns.Select(c => c.Name));
        Assert.Equal([false, true, false, false], import.Columns.Select(c => c.IsType));
        Assert.Equal("autodesk.unit.unit:millimeters-1.0.1", import.Columns[1].UnitTypeId);
        Assert.Equal(["uid-1", "uid-2"], import.Rows.Select(r => r.UniqueId));
        Assert.Equal(2, import.Rows[0].SheetRow);
        Assert.Equal(["North", "200", "No", "12.5"], import.Rows[0].Values);
        Assert.True(import.HasBaseline);
        Assert.Empty(import.Warnings);
    }

    [Fact]
    public void A_renamed_or_reordered_column_is_still_matched_by_its_header()
    {
        var book = AsRead(SyncWorkbookLayout.ToSheets(Table(), Exported));
        var data = book["Walls"].Select(r => (IReadOnlyList<string>)r.Reverse().ToList()).ToList(); // Columns reversed in Excel.
        book.Remove("Walls");
        book["Renamed sheet"] = data;

        var import = SyncWorkbookLayout.Parse(book);

        Assert.Equal("Renamed sheet", import.SheetName);
        Assert.Equal(["Area", "Fire Rated", "Width", "Comments"], import.Columns.Select(c => c.Name));
        Assert.Equal(["12.5", "No", "200", "North"], import.Rows[0].Values);
        Assert.Equal(["12.5", "No", "200", "North"], import.Rows[0].Baseline);
    }

    [Fact]
    public void A_hand_made_sheet_works_without_metadata_and_says_so()
    {
        var book = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>
        {
            ["Sheet1"] = [["ElementId", "Mark", "Width (Type) [mm]"], ["101", "W1", "250"], ["", "", ""], ["abc", "", ""]],
        };

        var import = SyncWorkbookLayout.Parse(book);

        Assert.Null(import.Source);
        Assert.Equal([("Mark", (bool?)null), ("Width", true)], import.Columns.Select(c => (c.Name, c.IsType)));
        var row = Assert.Single(import.Rows);
        Assert.Equal(101, row.ElementId);
        Assert.Null(row.Baseline);
        Assert.Contains(import.Warnings, w => w.Contains("no record of the exported values", StringComparison.Ordinal));
        Assert.Contains(import.Warnings, w => w.Contains("Row 4", StringComparison.Ordinal));
    }

    [Fact]
    public void Repeated_rows_and_headers_are_skipped_with_a_warning()
    {
        var book = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>
        {
            ["Data"] = [["UniqueId", "Mark", "mark"], ["u1", "A", "B"], ["u1", "C", "D"]],
        };

        var import = SyncWorkbookLayout.Parse(book);

        Assert.Equal(["Mark"], import.Columns.Select(c => c.Header));
        Assert.Equal(["A"], Assert.Single(import.Rows).Values);
        Assert.Equal(2, import.Warnings.Count(w => w.Contains("Column", StringComparison.Ordinal) || w.Contains("Row 3", StringComparison.Ordinal)));
    }

    [Fact]
    public void Refuses_a_workbook_without_element_ids_or_from_a_newer_version()
    {
        var plain = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>> { ["Sheet1"] = [["Mark"], ["A"]] };
        Assert.Throws<SyncFormatException>(() => SyncWorkbookLayout.Parse(plain));

        var book = AsRead(SyncWorkbookLayout.ToSheets(Table(), Exported));
        var meta = book[SyncWorkbookLayout.MetadataSheet].ToList();
        meta[0] = ["AnonGee Parameter Sync", "2"];
        book[SyncWorkbookLayout.MetadataSheet] = meta;
        Assert.Contains("newer", Assert.Throws<SyncFormatException>(() => SyncWorkbookLayout.Parse(book)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Width (Type) [mm]", "Width", true, "mm")]
    [InlineData("Comments", "Comments", null, "")]
    [InlineData("Area [m²]", "Area", null, "m²")]
    [InlineData("Size [A] (Type)", "Size [A]", true, "")]
    public void Headers_read_back_into_name_scope_and_unit(string header, string name, bool? isType, string unit) =>
        Assert.Equal((name, isType, unit), SyncKeys.ParseHeader(header));
}
