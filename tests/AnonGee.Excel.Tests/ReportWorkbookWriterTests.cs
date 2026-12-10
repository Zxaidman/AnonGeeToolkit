using AnonGee.Core.Reports;
using ClosedXML.Excel;

namespace AnonGee.Excel.Tests;

public class ReportWorkbookWriterTests
{
    private static readonly ReportDocument Report = new(
        "Model Health",
        "Tower.rvt",
        new DateTime(2026, 12, 10, 9, 30, 0),
        [new ReportFact("Score", "82 / 100", ReportStatus.Good), new ReportFact("Model", "Tower")],
        [
            new ReportTable("Warnings", ["Warning", "Elements"], [["Overlap", 12], ["Duplicate", 4]]) { Description = "Revit warnings by type" },
            new ReportTable("CAD imports", ["Name"], []),
        ]);

    [Fact]
    public void Summary_comes_first_then_each_table()
    {
        var sheets = ReportWorkbookWriter.ToSheets(Report);

        Assert.Equal(["Summary", "Warnings", "CAD imports"], sheets.Select(s => s.Name));
        Assert.Equal("Good", sheets[0].Rows[0][2]);
        Assert.Null(sheets[0].Rows[1][2]);
        Assert.Contains("Tower.rvt", sheets[0].Title, StringComparison.Ordinal);
        Assert.Equal("Revit warnings by type", sheets[1].Title);
        Assert.Equal("CAD imports", sheets[2].Title);
    }

    [Fact]
    public void Writes_a_workbook_with_numbers_as_numbers()
    {
        var path = Path.Combine(Path.GetTempPath(), $"anongee-report-{Guid.NewGuid():N}.xlsx");
        try
        {
            ReportWorkbookWriter.Write(path, Report);

            using var workbook = new XLWorkbook(path);
            Assert.Equal(3, workbook.Worksheets.Count);
            var warnings = workbook.Worksheet("Warnings");
            // Title row 1, blank row 2, header row 3, data from row 4.
            Assert.Equal("Elements", warnings.Cell(3, 2).GetString());
            Assert.Equal(12, warnings.Cell(4, 2).GetDouble());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
