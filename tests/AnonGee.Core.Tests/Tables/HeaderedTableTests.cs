using AnonGee.Core.Tables;

namespace AnonGee.Core.Tests.Tables;

public class HeaderedTableTests
{
    private static readonly TableColumn[] Columns =
    [
        TableColumn.RequiredColumn("Number", "Sheet No"),
        TableColumn.RequiredColumn("Name", "Title"),
        TableColumn.OptionalColumn("Views"),
    ];

    private static string[] Row(params string[] cells) => cells;

    [Fact]
    public void Finds_the_header_below_a_title_and_reads_rows_by_key()
    {
        var table = HeaderedTable.Parse(
        [
            Row("Drawing register", "", ""),
            Row("", "", ""),
            Row("Title", "sheet_no", "Drawn By"),
            Row("Ground floor", "A101", "AK"),
            Row("", "", ""),
            Row("First floor", "A102", ""),
        ], Columns);

        Assert.Equal(3, table.HeaderRow);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("A101", table.Rows[0]["Number"]);
        Assert.Equal("Ground floor", table.Rows[0]["Name"]);
        Assert.Equal(4, table.Rows[0].SourceRow);
        Assert.Equal(6, table.Rows[1].SourceRow);
        Assert.False(table.Has("Views"));
        Assert.Equal(string.Empty, table.Rows[0]["Views"]);
    }

    [Fact]
    public void Unknown_headers_come_back_as_extra_columns_in_order_with_blank_cells()
    {
        var table = HeaderedTable.Parse(
        [
            Row("Number", "Checked By", "Name", "Drawn By"),
            Row("A101", "", "Plan", "AK"),
        ], Columns);

        Assert.Equal(["Checked By", "Drawn By"], table.ExtraHeaders);
        Assert.Equal(
            [new KeyValuePair<string, string>("Checked By", ""), new KeyValuePair<string, string>("Drawn By", "AK")],
            table.Rows[0].Extra);
    }

    [Fact]
    public void Short_rows_read_as_empty_cells_and_values_are_trimmed()
    {
        var table = HeaderedTable.Parse([Row("Number", "Name", "Views"), Row("  A1 ")], Columns);

        Assert.Equal("A1", table.Rows[0]["Number"]);
        Assert.Equal(string.Empty, table.Rows[0]["Views"]);
    }

    [Fact]
    public void Repeated_headers_keep_the_first_column_and_warn()
    {
        var table = HeaderedTable.Parse([Row("Number", "Name", "Number", "Note", "note"), Row("A1", "X", "B2", "n1", "n2")], Columns);

        Assert.Equal("A1", table.Rows[0]["Number"]);
        Assert.Equal(["Note"], table.ExtraHeaders);
        Assert.Equal(2, table.Warnings.Count);
        Assert.Contains("Column C", table.Warnings[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_required_column_is_refused_with_the_column_names()
    {
        var ex = Assert.Throws<TableFormatException>(() => HeaderedTable.Parse([Row("Number", "Views"), Row("A1", "")], Columns));
        Assert.Contains("\"Name\"", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_alias_claimed_by_two_columns_is_a_programming_error() =>
        Assert.Throws<ArgumentException>(() => HeaderedTable.Parse([Row("a")],
            [TableColumn.RequiredColumn("A", "Same"), TableColumn.OptionalColumn("B", "same")]));

    [Theory]
    [InlineData(0, "A")]
    [InlineData(25, "Z")]
    [InlineData(26, "AA")]
    [InlineData(701, "ZZ")]
    [InlineData(702, "AAA")]
    public void Column_letters_match_excel(int index, string letters) =>
        Assert.Equal(letters, HeaderedTable.ColumnLetter(index));

    [Fact]
    public void Normalize_ignores_case_spaces_and_punctuation() =>
        Assert.Equal("sheetno", HeaderedTable.Normalize(" Sheet_No. "));
}
