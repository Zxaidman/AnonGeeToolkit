using ClosedXML.Excel;

namespace AnonGee.Excel.Tests;

public sealed class BandedWorkbookWriterTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"anongee-banded-{Guid.NewGuid():N}.xlsx");

    [Fact]
    public void Writes_title_band_header_and_typed_body()
    {
        var sheet = new BandedSheet("Column: Schedule", [["Columns"], ["", ""], ["Mark", "Volume"], ["C1", 12L], ["C2", 1.5]], HeaderRow: 3)
        {
            ColumnWidths = [8, 12],
        };

        BandedWorkbookWriter.Write(_path, [sheet, sheet with { Rows = [] }]);

        using var workbook = new XLWorkbook(_path);
        var ws = Assert.Single(workbook.Worksheets);
        Assert.Equal("Column_ Schedule", ws.Name);
        Assert.True(ws.Cell(1, 1).IsMerged());
        Assert.True(ws.Cell(3, 1).Style.Font.Bold);
        Assert.Equal(12, ws.Cell(4, 2).GetDouble());
        Assert.Equal(BandedWorkbookWriter.IntegerFormat, ws.Cell(4, 2).Style.NumberFormat.Format);
        Assert.Equal(BandedWorkbookWriter.DecimalFormat, ws.Cell(5, 2).Style.NumberFormat.Format);
        Assert.Equal(XLAlignmentHorizontalValues.Left, ws.Cell(4, 1).Style.Alignment.Horizontal);
        Assert.Equal(12, ws.Column(2).Width);
        Assert.Equal(XLPageOrientation.Landscape, ws.PageSetup.PageOrientation);
        Assert.Equal(3, ws.SheetView.SplitRow);
    }

    [Fact]
    public void Zebra_shades_every_second_body_row_only_when_asked()
    {
        IReadOnlyList<IReadOnlyList<object?>> rows = [["T"], ["H"], ["a"], ["b"]];
        BandedWorkbookWriter.Write(_path, [new BandedSheet("S", rows, 2) { Zebra = true }, new BandedSheet("P", rows, 2) { Zebra = false }]);

        using var workbook = new XLWorkbook(_path);
        var zebra = workbook.Worksheet("S");
        var plain = workbook.Worksheet("P");
        Assert.NotEqual(zebra.Cell(3, 1).Style.Fill.BackgroundColor, zebra.Cell(4, 1).Style.Fill.BackgroundColor);
        Assert.Equal(plain.Cell(3, 1).Style.Fill.BackgroundColor, plain.Cell(4, 1).Style.Fill.BackgroundColor);
    }

    public void Dispose() => File.Delete(_path);
}
