using AnonGee.Core.Elements;
using AnonGee.Core.ModelHealth;
using AnonGee.Core.Reports;

namespace AnonGee.Core.Tests.ModelHealth;

public class HealthReportTests
{
    private static readonly DateTime ReadAt = new(2026, 12, 10, 10, 0, 0);

    private static HealthScan Scan(
        IReadOnlyList<WarningRecord>? warnings = null,
        IReadOnlyList<FamilyUsageInfo>? families = null,
        IReadOnlyList<CadInstanceInfo>? cad = null,
        IReadOnlyList<HealthMeasure>? measures = null) =>
        new("Tower", @"C:\Models\Tower.rvt", ReadAt, warnings ?? [], families ?? [], cad ?? [], measures ?? []);

    private static WarningRecord Warning(string type, string text, params long[] ids) => new(type, text, "Warning", ids, []);

    private static CadInstanceInfo Cad(long id, bool linked, bool viewSpecific) =>
        new(id, 900, "plan.dwg", "dwg", linked, viewSpecific, viewSpecific ? 5 : -1, viewSpecific ? "Level 1" : "", "Level 1", false, "");

    [Fact]
    public void Clean_model_scores_100_and_is_good()
    {
        var report = HealthReport.Build(Scan());

        Assert.Equal(100, report.Score);
        Assert.Equal(HealthStatus.Good, report.Rating);
        Assert.Equal("Good", report.RatingText);
        Assert.All(report.Metrics.Where(m => !m.Rule.IsInformational), m => Assert.Equal(HealthStatus.Good, m.Status));
    }

    [Fact]
    public void Score_weights_each_check_by_its_penalty()
    {
        var rules = new[]
        {
            new HealthRule("a", "A", 0, 10, 3, "x"),
            new HealthRule("b", "B", 0, 10, 1, "x"),
        };
        var scan = Scan(measures: [HealthMeasure.Count("a", 5), HealthMeasure.Count("b", 20)]);

        var report = HealthReport.Build(scan, rules);

        // Penalties 0.5 (weight 3) and 1 (weight 1): 100 × (1 − 2.5 / 4) = 37.5 → 38.
        Assert.Equal(38, report.Score);
        Assert.Equal(HealthStatus.Poor, report.Rating);
    }

    [Fact]
    public void Unmeasured_check_is_listed_but_not_scored()
    {
        var rules = new[] { new HealthRule("a", "A", 0, 10, 1, "x"), new HealthRule("size", "Size", 1, 2, 5, "x", "MB") };
        var scan = Scan(measures: [HealthMeasure.Count("a", 0), HealthMeasure.Missing("size", "Cloud model: size not on disk")]);

        var report = HealthReport.Build(scan, rules);

        Assert.Equal(100, report.Score);
        var size = report.Metric("size")!;
        Assert.Equal(HealthStatus.Info, size.Status);
        Assert.Equal("n/a", size.ValueText);
        Assert.Equal("Cloud model: size not on disk", size.GuideText);
    }

    [Fact]
    public void Checks_without_a_figure_are_left_out()
    {
        var report = HealthReport.Build(Scan());

        Assert.Null(report.Metric(HealthKeys.FileSize));
        Assert.NotNull(report.Metric(HealthKeys.Warnings));
    }

    [Fact]
    public void Warnings_are_grouped_and_counted()
    {
        var scan = Scan(warnings:
        [
            Warning("g1", "Highlighted walls overlap.", 3, 1),
            Warning("g1", "Highlighted walls overlap.", 1, 7),
            Warning("g2", "Room is not enclosed.", 9),
        ]);

        var report = HealthReport.Build(scan);

        var warnings = report.Metric(HealthKeys.Warnings)!;
        Assert.Equal(3, warnings.Value);
        Assert.Equal([1L, 3, 7, 9], warnings.ElementIds);
        Assert.Equal(2, report.WarningGroups.Count);
        Assert.Equal("Highlighted walls overlap.", report.WarningGroups[0].Description);
        Assert.Equal(2, report.WarningGroups[0].Count);
        Assert.Equal([1L, 3, 7], report.WarningGroups[0].ElementIds);
    }

    [Fact]
    public void Families_and_cad_figures_are_derived()
    {
        var scan = Scan(
            families:
            [
                new FamilyUsageInfo(1, "Desk", "Furniture", false, 2, 10, [11, 12]),
                new FamilyUsageInfo(2, "Odd roof", "Roofs", true, 1, 2, [21, 22]),
                new FamilyUsageInfo(3, "Tag", "Door Tags", false, 1, 0, []),
            ],
            cad: [Cad(100, linked: false, viewSpecific: true), Cad(101, linked: true, viewSpecific: false), Cad(102, linked: false, viewSpecific: false)]);

        var report = HealthReport.Build(scan);

        Assert.Equal(2, report.Metric(HealthKeys.InPlace)!.Value);
        Assert.Equal([21L, 22], report.Metric(HealthKeys.InPlace)!.ElementIds);
        Assert.Equal(2, report.Metric(HealthKeys.CadImports)!.Value);
        Assert.Equal([100L, 102], report.Metric(HealthKeys.CadImports)!.ElementIds);
        Assert.Equal([101L, 102], report.Metric(HealthKeys.CadIn3D)!.ElementIds);
        Assert.Equal(3, report.Metric(HealthKeys.Families)!.Value);
        Assert.Equal(1, report.Metric(HealthKeys.FamiliesNotPlaced)!.Value);
        Assert.Equal("Odd roof", Assert.Single(report.InPlaceFamilies).Name);
    }

    [Fact]
    public void Revit_figure_overrides_a_derived_one()
    {
        var scan = Scan(measures: [new HealthMeasure(HealthKeys.Families, 42, [])]);

        Assert.Equal(42, HealthReport.Build(scan).Metric(HealthKeys.Families)!.Value);
    }

    [Theory]
    [InlineData(312.44, "312.4 MB")]
    [InlineData(1024, "1,024 MB")]
    public void File_size_shows_one_decimal_and_unit(double mb, string expected)
    {
        var report = HealthReport.Build(Scan(measures: [HealthMeasure.Count(HealthKeys.FileSize, mb)]));

        Assert.Equal(expected, report.Metric(HealthKeys.FileSize)!.ValueText);
    }

    [Fact]
    public void Document_has_score_fact_and_four_tables()
    {
        var report = HealthReport.Build(Scan(warnings: [Warning("g", "W", 1)], cad: [Cad(5, false, true)]));

        var document = HealthReportDocument.From(report, "AnonGee 3.1.0");

        Assert.Equal("Model Health", document.Title);
        Assert.Contains("Tower.rvt", document.Subtitle, StringComparison.Ordinal);
        Assert.Equal("Health score", document.Facts[0].Label);
        Assert.Equal($"{report.Score} / 100", document.Facts[0].Value);
        Assert.Equal(["Checks", "Warnings", "In-place families", "CAD files"], document.Tables.Select(t => t.Name));
        Assert.Equal("5", document.Tables[3].Rows[0][6]);
        Assert.Equal("AnonGee 3.1.0", document.Generator);
        Assert.Contains("Health score", HtmlReportWriter.Render(document), StringComparison.Ordinal);
    }

    [Fact]
    public void Id_list_is_capped_for_excel()
    {
        var ids = Enumerable.Range(1, HealthReportDocument.MaxIdsPerCell + 5).Select(i => (long)i).ToList();

        var text = HealthReportDocument.IdList(ids);

        Assert.EndsWith("… (+5 more)", text, StringComparison.Ordinal);
        Assert.Equal("1; 2", HealthReportDocument.IdList([1, 2]));
    }
}
