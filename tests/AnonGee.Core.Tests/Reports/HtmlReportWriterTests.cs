using AnonGee.Core.Reports;

namespace AnonGee.Core.Tests.Reports;

public class HtmlReportWriterTests
{
    private static ReportDocument Sample(params ReportTable[] tables) => new(
        "Model Health",
        "Tower <A>.rvt",
        new DateTime(2026, 12, 10, 14, 5, 0),
        [new ReportFact("Warnings", "1,204", ReportStatus.Poor, "Aim for under 100")],
        tables);

    [Fact]
    public void Model_text_is_encoded_never_run()
    {
        var table = new ReportTable("Families", ["Name"], [["<script>alert(1)</script>"]]);

        var html = HtmlReportWriter.Render(Sample(table));

        Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html, StringComparison.Ordinal);
        Assert.Contains("Tower &lt;A&gt;.rvt", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Is_self_contained()
    {
        var html = HtmlReportWriter.Render(Sample(new ReportTable("T", ["A"], [["x"]])));

        Assert.StartsWith("<!DOCTYPE html>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("http://", html, StringComparison.Ordinal);
        Assert.DoesNotContain("https://", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<link", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Numeric_columns_are_right_aligned_and_grouped()
    {
        var table = new ReportTable("Warnings", ["Warning", "Elements"], [["Overlap", 12345], ["Duplicate", null]]);

        var html = HtmlReportWriter.Render(Sample(table));

        Assert.Contains("<th class=\"n\">Elements</th>", html, StringComparison.Ordinal);
        Assert.Contains("<td class=\"n\">12,345</td>", html, StringComparison.Ordinal);
        Assert.Contains("<th>Warning</th>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_table_shows_its_empty_text()
    {
        var table = new ReportTable("CAD imports", ["Name"], []) { EmptyText = "No CAD in this model." };

        var html = HtmlReportWriter.Render(Sample(table));

        Assert.Contains("No CAD in this model.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<table>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Facts_carry_their_status()
    {
        var html = HtmlReportWriter.Render(Sample());

        Assert.Contains("class=\"fact poor\"", html, StringComparison.Ordinal);
        Assert.Contains("Aim for under 100", html, StringComparison.Ordinal);
        Assert.Contains("2026-12-10 14:05", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Navigation_lists_tables_when_more_than_one()
    {
        var one = HtmlReportWriter.Render(Sample(new ReportTable("A", ["x"], [])));
        var two = HtmlReportWriter.Render(Sample(new ReportTable("A", ["x"], []), new ReportTable("B", ["x"], [])));

        Assert.DoesNotContain("<nav>", one, StringComparison.Ordinal);
        Assert.Contains("<a href=\"#t2\">B", two, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "Yes")]
    [InlineData(1234567L, "1,234,567")]
    [InlineData(2.5, "2.5")]
    [InlineData(null, "")]
    public void Values_format_invariantly(object? value, string expected) =>
        Assert.Equal(expected, HtmlReportWriter.FormatValue(value));

    [Fact]
    public void Write_saves_utf8_without_bom()
    {
        var path = Path.Combine(Path.GetTempPath(), $"anongee-report-{Guid.NewGuid():N}.html");
        try
        {
            HtmlReportWriter.Write(path, Sample(new ReportTable("Ä", ["x"], [["é"]])));
            var bytes = File.ReadAllBytes(path);
            Assert.Equal((byte)'<', bytes[0]);
            Assert.Contains(System.Net.WebUtility.HtmlEncode("é"), File.ReadAllText(path), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
