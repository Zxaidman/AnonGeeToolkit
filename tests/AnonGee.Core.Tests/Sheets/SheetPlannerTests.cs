using AnonGee.Core.Sheets;
using AnonGee.Core.Tables;

namespace AnonGee.Core.Tests.Sheets;

public class SheetPlannerTests
{
    private static readonly TitleBlockType A1 = new(10, "AG Title Block", "A1");
    private static readonly TitleBlockType A3 = new(11, "AG Title Block", "A3");
    private static readonly TitleBlockType Other = new(12, "Client Border", "A1");

    private static readonly PlaceableView Level1 = new(100, "Level 1", "Floor Plan", PlaceableKind.View, null);
    private static readonly PlaceableView Level1Ceiling = new(101, "Level 1", "Ceiling Plan", PlaceableKind.View, null);
    private static readonly PlaceableView Level2 = new(102, "Level 2", "Floor Plan", PlaceableKind.View, null);
    private static readonly PlaceableView Placed = new(103, "Section 1", "Section", PlaceableKind.View, "A900");
    private static readonly PlaceableView Legend = new(104, "Key", "Legend", PlaceableKind.Legend, null);
    private static readonly PlaceableView Schedule = new(105, "Door Schedule", "Schedule", PlaceableKind.Schedule, null);

    private static SheetCatalog Catalog(params ExistingSheet[] sheets) =>
        new(sheets, [A1, A3, Other], [Level1, Level1Ceiling, Level2, Placed, Legend, Schedule], ["Drawn By", "Checked By", "Scale Note"]);

    private static ExistingSheet Sheet(string number, string name, long? titleBlock = 10, long[]? views = null, Dictionary<string, string>? values = null) =>
        new(number.GetHashCode(StringComparison.Ordinal), number, name, titleBlock, views ?? [], values ?? []);

    private static SheetList List(params string[][] rows) =>
        SheetListFormat.Read(HeaderedTable.Parse(rows, SheetListFormat.Columns));

    private static readonly string[] Header = ["Sheet Number", "Sheet Name", "Title Block", "Views", "Drawn By"];

    private static SheetPlanItem Single(SheetList list, SheetCatalog catalog, SheetPlanOptions? options = null) =>
        Assert.Single(SheetPlanner.Plan(list, catalog, options ?? new SheetPlanOptions()).Items);

    [Fact]
    public void New_row_creates_a_sheet_with_its_title_block_views_and_values()
    {
        var item = Single(List(Header, ["A101", "Ground Floor", "AG Title Block : A1", "Level 2; Key; Door Schedule", "AK"]), Catalog());

        Assert.Equal(SheetAction.Create, item.Action);
        Assert.Equal(A1.Id, item.TitleBlockId);
        Assert.Equal("Ground Floor", item.NewName);
        Assert.Equal([Level2, Legend, Schedule], item.ViewsToPlace);
        Assert.Equal([new ParameterChange("Drawn By", "", "AK")], item.Parameters);
        Assert.Empty(item.Problems);
    }

    [Fact]
    public void Existing_sheet_that_matches_is_unchanged_including_number_formatting()
    {
        var catalog = Catalog(Sheet("A101", "Ground Floor", views: [Level1.Id], values: new() { ["Drawn By"] = "AK" }));
        var item = Single(List(Header, ["a101", "Ground Floor", "", "Level 1", "AK"]), catalog);

        Assert.Equal(SheetAction.Unchanged, item.Action);
        Assert.Empty(item.ViewsToPlace);
        Assert.Empty(item.Problems);
    }

    [Fact]
    public void Existing_sheet_gets_only_what_differs_and_blank_cells_leave_values_alone()
    {
        var catalog = Catalog(Sheet("A101", "Ground", values: new() { ["Drawn By"] = "AK", ["Checked By"] = "JS" }));
        var item = Single(List(["Sheet Number", "Sheet Name", "Drawn By", "Checked By"], ["A101", "Ground Floor", "", "MR"]), catalog);

        Assert.Equal(SheetAction.Update, item.Action);
        Assert.Equal("Ground Floor", item.NewName);
        Assert.Equal([new ParameterChange("Checked By", "JS", "MR")], item.Parameters);
        Assert.Null(item.TitleBlockId);
    }

    [Fact]
    public void Updating_can_be_turned_off()
    {
        var item = Single(List(Header, ["A101", "Renamed", "", "", ""]), Catalog(Sheet("A101", "Ground")),
            new SheetPlanOptions { UpdateExisting = false });

        Assert.Equal(SheetAction.Skip, item.Action);
        Assert.False(item.WillApply);
    }

    [Fact]
    public void Title_block_change_is_planned_only_when_it_differs()
    {
        var catalog = Catalog(Sheet("A101", "Ground", titleBlock: A1.Id));
        var same = Single(List(Header, ["A101", "Ground", "AG Title Block : A1", "", ""]), catalog);
        Assert.Equal(SheetAction.Unchanged, same.Action);
        Assert.Null(same.TitleBlockId);

        var byTypeName = Single(List(Header, ["A101", "Ground", "A3", "", ""]), catalog);
        Assert.Equal(A3.Id, byTypeName.TitleBlockId);

        var change = Single(List(Header, ["A101", "Ground", "AG Title Block: A3", "", ""]), catalog);
        Assert.Equal(SheetAction.Update, change.Action);
        Assert.Equal(A3.Id, change.TitleBlockId);
        Assert.Contains("title block → AG Title Block : A3", change.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void Ambiguous_or_unknown_title_block_stops_a_new_row_but_not_an_update()
    {
        var created = Single(List(Header, ["A101", "Ground", "A1", "", ""]), Catalog());
        Assert.Equal(SheetAction.Error, created.Action);
        Assert.Contains("several types", created.Problems[0], StringComparison.Ordinal);

        var updated = Single(List(Header, ["A101", "Renamed", "Nope", "", ""]), Catalog(Sheet("A101", "Ground")));
        Assert.Equal(SheetAction.Update, updated.Action);
        Assert.Contains("not loaded", updated.Problems[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Default_title_block_applies_to_new_sheets_without_one()
    {
        var item = Single(List(Header, ["A101", "Ground", "", "", ""]), Catalog(), new SheetPlanOptions { DefaultTitleBlockId = A3.Id });
        Assert.Equal(A3.Id, item.TitleBlockId);

        var none = Single(List(Header, ["A101", "Ground", "", "", ""]), Catalog());
        Assert.Equal(SheetAction.Create, none.Action);
        Assert.Equal(["no title block"], none.Problems);
    }

    [Fact]
    public void Missing_and_repeated_numbers_are_errors()
    {
        var plan = SheetPlanner.Plan(List(Header, ["", "No number", "", "", ""], ["A1", "First", "", "", ""], ["a1", "Again", "", "", ""]),
            Catalog(), new SheetPlanOptions());

        Assert.Equal([SheetAction.Error, SheetAction.Create, SheetAction.Error], plan.Items.Select(i => i.Action));
        Assert.Equal("no sheet number", plan.Items[0].Problems[0]);
        Assert.Equal("number repeats row 3", plan.Items[2].Problems[0]);
        Assert.Equal(2, plan.Count(SheetAction.Error));
    }

    [Fact]
    public void Views_are_found_by_qualified_name_and_problems_do_not_stop_the_row()
    {
        var item = Single(List(Header, ["A101", "Ground", "AG Title Block : A1",
            "Level 1;Ceiling Plan: Level 1;Section 1;Ghost", ""]), Catalog());

        Assert.Equal(SheetAction.Create, item.Action);
        Assert.Equal([Level1Ceiling], item.ViewsToPlace);
        Assert.Equal(3, item.Problems.Count);
        Assert.Contains("several views", item.Problems[0], StringComparison.Ordinal);
        Assert.Contains("already on sheet A900", item.Problems[1], StringComparison.Ordinal);
        Assert.Contains("not found", item.Problems[2], StringComparison.Ordinal);
    }

    [Fact]
    public void A_view_goes_to_the_first_row_that_asks_but_legends_repeat()
    {
        var plan = SheetPlanner.Plan(List(Header,
            ["A1", "One", "A3", "Level 2; Key", ""],
            ["A2", "Two", "A3", "Level 2; Key", ""]), Catalog(), new SheetPlanOptions());

        Assert.Equal([Level2, Legend], plan.Items[0].ViewsToPlace);
        Assert.Equal([Legend], plan.Items[1].ViewsToPlace);
        Assert.Contains("already planned for sheet A1", plan.Items[1].Problems[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Placing_views_can_be_turned_off()
    {
        var item = Single(List(Header, ["A101", "Ground", "A3", "Level 2", ""]), Catalog(), new SheetPlanOptions { PlaceViews = false });
        Assert.Empty(item.ViewsToPlace);
    }

    [Fact]
    public void Unknown_parameter_columns_are_reported_per_row()
    {
        var item = Single(List(["Sheet Number", "Sheet Name", "Approver"], ["A1", "X", "MR"]), Catalog(Sheet("A1", "X")));

        Assert.Equal(SheetAction.Unchanged, item.Action);
        Assert.Equal(["no parameter \"Approver\""], item.Problems);
    }

    [Theory]
    [InlineData("1200 mm", "1200", true)]
    [InlineData("1200 mm", "1200.0 mm", true)]
    [InlineData("1200 mm", "1200 m", false)]
    [InlineData("A-101", "A-101", true)]
    [InlineData("12 of 20", "12", false)]
    [InlineData("1:100", "1", false)]
    [InlineData("AK", "ak", false)]
    public void Values_compare_as_people_read_them(string current, string wanted, bool same) =>
        Assert.Equal(same, ValueText.SameValue(current, wanted));

    [Fact]
    public void Views_cell_splits_on_semicolons_and_lines_and_keeps_commas() =>
        Assert.Equal(["Level 1, North", "Level 2", "Key"], SheetListFormat.SplitViews("Level 1, North; Level 2\nKey;;level 2"));
}

public class SheetListExportTests
{
    [Fact]
    public void Export_reads_back_as_unchanged()
    {
        var a1 = new TitleBlockType(10, "AG", "A1");
        var level = new PlaceableView(100, "Level 1", "Floor Plan", PlaceableKind.View, "A10");
        var ceiling = new PlaceableView(101, "Level 1", "Ceiling Plan", PlaceableKind.View, null);
        var key = new PlaceableView(102, "Key", "Legend", PlaceableKind.Legend, null);
        var catalog = new SheetCatalog(
        [
            new ExistingSheet(1, "A10", "Ground", 10, [100, 102], new Dictionary<string, string> { ["Drawn By"] = "AK", ["Sheet Number"] = "A10" }),
            new ExistingSheet(2, "A2", "Cover", null, [], new Dictionary<string, string>()),
        ], [a1], [level, ceiling, key], ["Drawn By", "Checked By", "Sheet Number"]);

        var (headers, rows) = SheetListFormat.Export(catalog);

        Assert.Equal(["Sheet Number", "Sheet Name", "Title Block", "Views", "Drawn By"], headers);
        Assert.Equal(["A2", "Cover", "", "", ""], rows[0]);
        Assert.Equal(["A10", "Ground", "AG : A1", "Floor Plan: Level 1; Key", "AK"], rows[1]);

        var list = SheetListFormat.Read(AnonGee.Core.Tables.HeaderedTable.Parse([headers, .. rows], SheetListFormat.Columns));
        var plan = SheetPlanner.Plan(list, catalog, new SheetPlanOptions());
        Assert.All(plan.Items, i => Assert.Equal(SheetAction.Unchanged, i.Action));
        Assert.All(plan.Items, i => Assert.Empty(i.Problems));
    }
}
