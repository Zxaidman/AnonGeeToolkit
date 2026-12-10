namespace AnonGee.Excel.Tests;

public sealed class WorkbookRoundTripTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"anongee-{Guid.NewGuid():N}.xlsx");

    [Fact]
    public void Writes_tables_and_reads_them_back_as_text()
    {
        var table = new SheetTable("Rebar: Schedule/1", ["Mark", "Dia", "Length"],
        [
            ["A1", 12, 1500.5],
            ["A2", 16, null],
        ])
        { Title = "Bar bending schedule" };

        WorkbookWriter.Write(_path, [table, table with { Title = null }]);

        var names = WorkbookReader.SheetNames(_path);
        Assert.Equal(["Rebar_ Schedule_1", "Rebar_ Schedule_1 (2)"], names);

        var rows = WorkbookReader.Read(_path, names[0])!;
        Assert.Equal("Bar bending schedule", rows[0][0]);
        Assert.Equal(["Mark", "Dia", "Length"], rows[2]);
        Assert.Equal(["A1", "12", "1500.5"], rows[3]);
        Assert.Equal(["A2", "16", ""], rows[4]);

        var second = WorkbookReader.ReadAll(_path)[names[1]];
        Assert.Equal(["Mark", "Dia", "Length"], second[0]);
    }

    [Fact]
    public void Legacy_xls_is_refused_with_advice() =>
        Assert.Contains(".xlsx", Assert.Throws<NotSupportedException>(() => WorkbookReader.SheetNames("old.xls")).Message, StringComparison.Ordinal);

    [Fact]
    public void Sheet_names_are_unique_and_at_most_31_characters()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var longName = new string('x', 40);
        Assert.Equal(new string('x', 31), WorkbookWriter.UniqueSheetName(longName, used));
        Assert.Equal(new string('x', 27) + " (2)", WorkbookWriter.UniqueSheetName(longName, used));
        Assert.Equal("Sheet", WorkbookWriter.UniqueSheetName(" '' ", used));
        Assert.Equal("a_b", WorkbookWriter.UniqueSheetName("a/b", used));
    }

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }
}
