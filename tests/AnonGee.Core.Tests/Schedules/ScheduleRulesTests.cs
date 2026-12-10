using System.Text;
using AnonGee.Core.Schedules;

namespace AnonGee.Core.Tests.Schedules;

public sealed class TsvReaderTests
{
    [Fact]
    public void Splits_on_tabs_and_honours_quotes()
    {
        Assert.Equal(["a", "b\tc", "say \"hi\"", ""], TsvReader.ParseLine("a\t\"b\tc\"\t\"say \"\"hi\"\"\"\t"));
    }

    [Fact]
    public void Parses_every_line()
    {
        var rows = TsvReader.ParseText("Title\r\n\r\nMark\tCount\r\nC1\t3\r\n");

        Assert.Equal(4, rows.Count);
        Assert.Equal(["C1", "3"], rows[3]);
    }

    [Fact]
    public void Decodes_utf8_with_bom_and_falls_back_to_ansi()
    {
        var utf8 = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("12 m³")).ToArray();
        Assert.Equal("12 m³", TsvReader.Decode(utf8));

        // 0xB3 alone is not valid UTF-8; in Windows-1252 it is '³'.
        Assert.Equal("12 m³", TsvReader.Decode([0x31, 0x32, 0x20, 0x6D, 0xB3]));
    }
}

public sealed class UnitStripperTests
{
    [Theory]
    [InlineData("1,250 mm", 1250L)]
    [InlineData("  42 ", 42L)]
    [InlineData("-3 kN", -3L)]
    [InlineData("1.0 m", 1L)]
    [InlineData("25 %", 25L)]
    [InlineData("7 Kg/M", 7L)]
    [InlineData("4 sq m", 4L)]
    public void Whole_numbers_become_longs(string text, long expected)
    {
        Assert.Equal(expected, UnitStripper.Strip(text));
    }

    [Theory]
    [InlineData("3.5 m³", 3.5)]
    [InlineData("0.25 mÂ²", 0.25)]
    [InlineData("12.75", 12.75)]
    public void Fractions_become_doubles(string text, double expected)
    {
        Assert.Equal(expected, UnitStripper.Strip(text));
    }

    [Theory]
    [InlineData("12B")]
    [InlineData("10-20")]
    [InlineData("C1")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("5 bars")]
    public void Text_is_left_alone(string text)
    {
        Assert.Equal(text, UnitStripper.Strip(text));
    }
}

public sealed class ScheduleLayoutTests
{
    [Fact]
    public void Header_row_is_3_when_the_second_row_is_blank()
    {
        IReadOnlyList<IReadOnlyList<string>> rows = [["Title"], ["", " "], ["Mark", "Count"], ["C1", "3"]];
        Assert.Equal(3, ScheduleLayout.HeaderRow(rows));
    }

    [Fact]
    public void Header_row_is_2_otherwise()
    {
        IReadOnlyList<IReadOnlyList<string>> rows = [["Title"], ["Mark", "Count"], ["C1", "3"]];
        Assert.Equal(2, ScheduleLayout.HeaderRow(rows));
        Assert.Equal(2, ScheduleLayout.HeaderRow([["Title"]]));
    }

    [Fact]
    public void Column_width_ignores_the_title_and_is_clamped()
    {
        IReadOnlyList<IReadOnlyList<object?>> rows =
        [
            [new string('x', 200)],
            ["Mark"],
            ["C12"],
        ];

        Assert.Equal(5, ScheduleLayout.EstimateColumnWidth(rows, 0));
        Assert.Equal(45, ScheduleLayout.EstimateColumnWidth([["t"], [new string('x', 100)]], 0));
        Assert.Equal((10 * 0.92) + 0.7, ScheduleLayout.EstimateColumnWidth([["t"], [new string('x', 10)]], 0), 6);
    }
}

public sealed class ScheduleSheetDataTests
{
    [Fact]
    public void Pads_rows_and_strips_units_only_in_the_body()
    {
        IReadOnlyList<IReadOnlyList<string>> rows = [["Column Schedule"], [""], ["Mark", "Height"], ["C1", "3,000 mm"], ["C2"]];

        var data = ScheduleSheetData.Prepare(rows, stripUnits: true);

        Assert.Equal(3, data.HeaderRow);
        Assert.All(data.Cells, r => Assert.Equal(2, r.Count));
        Assert.Equal("Height", data.Cells[2][1]);
        Assert.Equal(3000L, data.Cells[3][1]);
        Assert.Equal(string.Empty, data.Cells[4][1]);
        Assert.Equal(2, data.ColumnWidths.Count);
    }

    [Fact]
    public void Leaves_text_when_not_stripping()
    {
        var data = ScheduleSheetData.Prepare([["T"], ["Mark", "Height"], ["C1", "3000"]], stripUnits: false);

        Assert.Equal(2, data.HeaderRow);
        Assert.Equal("3000", data.Cells[2][1]);
        Assert.Empty(ScheduleSheetData.Prepare([], true).Cells);
    }
}
