using AnonGee.Core.Tables;

namespace AnonGee.Excel.Tests;

public sealed class ReadTableTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"anongee-{Guid.NewGuid():N}.xlsx");

    private static readonly TableColumn[] Columns = [TableColumn.RequiredColumn("Number"), TableColumn.RequiredColumn("Name")];

    [Fact]
    public void Reads_a_written_sheet_by_column_name()
    {
        WorkbookWriter.Write(_path,
        [
            new SheetTable("Other", ["x"], [["1"]]),
            new SheetTable("Sheets", ["Name", "Drawn By", "Number"], [["Plan", "AK", "A101"], ["Section", null, 7]]) { Title = "Register" },
        ]);

        var table = WorkbookReader.ReadTable(_path, "Sheets", Columns);

        Assert.Equal(3, table.HeaderRow);
        Assert.Equal(["A101", "7"], table.Rows.Select(r => r["Number"]));
        Assert.Equal(["Drawn By"], table.ExtraHeaders);
        Assert.Equal(string.Empty, table.Rows[1].Extra[0].Value);
    }

    [Fact]
    public void Null_sheet_name_reads_the_first_sheet_and_unknown_names_are_refused()
    {
        WorkbookWriter.Write(_path, [new SheetTable("First", ["Number", "Name"], [["A1", "One"]])]);

        Assert.Equal("A1", WorkbookReader.ReadTable(_path, null, Columns).Rows[0]["Number"]);
        Assert.Throws<ArgumentException>(() => WorkbookReader.ReadTable(_path, "Missing", Columns));
    }

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }
}
