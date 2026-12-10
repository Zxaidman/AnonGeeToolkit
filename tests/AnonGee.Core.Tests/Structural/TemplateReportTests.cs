using AnonGee.Core.Geometry2D;
using Segment2 = AnonGee.Core.Structural.Segment2;
using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;
using FamilyParameter = AnonGee.Core.RcAutomation.FamilyParameter;

namespace AnonGee.Core.Tests.Structural;

/// <summary>Ported from tests/test_template_report.py: data in, Markdown out.</summary>
public sealed class TemplateReportTests
{
    private static KeyValuePair<string, string> Pair(string key, string value) => new(key, value);

    private static TemplateData Data() => new()
    {
        Model = new TemplateModel("RC TEMPLATE", @"C:\jobs\rc.rvt", 100000.0, string.Empty),
        Datum = new TemplateDatum(
            [new TemplateLevel("01 GROUND LVL.", 0.0), new TemplateLevel("00 FOUNDATION LVL.", -1500.0)],
            [new TemplateGrid("A", new Segment2(new Point2(0, -2000), new Point2(0, 14000))), new TemplateGrid("R1", null)]),
        Categories = [new TemplateCategory("Structural Columns", 4, 90)],
        Families =
        [
            new TemplateFamily("Structural Columns", "Concrete-Rectangular-Column", true,
            [
                new TemplateType("C-300x600", "C-300x600", [Pair("b", "300"), Pair("h", "600")]),
                new TemplateType("300 x 300mm", string.Empty, [Pair("b", "300"), Pair("h", "300")]),
            ]),
        ],
        Parameters = new TemplateParameters(
            [new BoundParameter("AG_BarMark", "spec:text", ["Structural Rebar"], true, true, "abc")],
            [new BoundParameter("Pour Number", "spec:int", ["Structural Columns"], true, false, string.Empty)],
            [new BoundParameter("Storey Height", "length", [], false, false, string.Empty)],
            [new FamilyParameterSet("Concrete-Rectangular-Column", [new FamilyParameter("b", "length", false, false), new FamilyParameter("Volume", "volume", false, true)])]),
        Views = new TemplateViews(["Structural Plan"], [new TemplateSheet("S-101", "FOUNDATION PLAN")], ["A1 Title : AnonGee"]),
    };

    private static readonly string Text = TemplateReport.Render(Data());

    [Fact]
    public void It_starts_with_the_models_name() => Assert.StartsWith("# RC TEMPLATE", Text, StringComparison.Ordinal);

    [Theory]
    [InlineData("## Datum")]
    [InlineData("## Categories")]
    [InlineData("## Families and types")]
    [InlineData("## Parameters")]
    [InlineData("## Views, sheets and title blocks")]
    [InlineData("### Shared")]
    [InlineData("### Project")]
    [InlineData("### Global")]
    [InlineData("### Family")]
    [InlineData("**C-300x600**")]
    [InlineData("b 300")]
    [InlineData("h 600")]
    [InlineData("not a straight line")]
    [InlineData("100000 mm")]
    [InlineData("survives a family reload")]
    [InlineData("| `Volume` |")]
    [InlineData("| `b` |")]
    [InlineData("Read-only")]
    public void The_report_contains(string fragment) => Assert.Contains(fragment, Text, StringComparison.Ordinal);

    [Fact]
    public void Levels_are_ordered_by_height_not_by_name() =>
        Assert.True(Text.IndexOf("00 FOUNDATION LVL.", StringComparison.Ordinal) < Text.IndexOf("01 GROUND LVL.", StringComparison.Ordinal));

    [Theory]
    [InlineData("autodesk.spec.aec:length-2.0.0", "length")]
    [InlineData("", "—")]
    [InlineData(null, "—")]
    public void A_long_revit_type_name_is_shortened(string? kind, string expected) => Assert.Equal(expected, TemplateReport.ShortKind(kind));

    [Fact]
    public void The_same_model_renders_identically() => Assert.Equal(TemplateReport.Render(Data()), TemplateReport.Render(Data()));

    [Theory]
    [InlineData("2026")]
    [InlineData("generated at")]
    [InlineData("Generated on")]
    public void There_is_no_timestamp(string word) => Assert.DoesNotContain(word, Text, StringComparison.Ordinal);

    [Fact]
    public void The_renderer_writes_the_order_it_was_given()
    {
        var text = TemplateReport.Render(Data() with { Categories = [new TemplateCategory("Walls", 1, 2), new TemplateCategory("Floors", 3, 4)] });
        Assert.True(text.IndexOf("| Walls |", StringComparison.Ordinal) < text.IndexOf("| Floors |", StringComparison.Ordinal));
    }

    [Fact]
    public void A_section_that_could_not_be_read_says_so_and_carries_on()
    {
        var text = TemplateReport.Render(Data() with { Categories = [], CategoriesError = "the collector threw" });
        Assert.Contains("could not be read: the collector threw", text, StringComparison.Ordinal);
        Assert.Contains("## Families and types", text, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_model_still_renders()
    {
        var text = TemplateReport.Render(new TemplateData());
        Assert.Contains("This model", text, StringComparison.Ordinal);
        Assert.Contains("Read-only", text, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(TemplateReport.Render(null)));
    }

    [Fact]
    public void A_missing_survey_offset_is_reported_not_invented()
    {
        var text = TemplateReport.Render(Data() with { Model = new TemplateModel("T", string.Empty, null, "this model has no survey point") });
        Assert.Contains("not readable", text, StringComparison.Ordinal);
        Assert.Contains("no survey point", text, StringComparison.Ordinal);
    }
}
