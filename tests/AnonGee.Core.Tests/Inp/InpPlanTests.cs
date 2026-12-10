using AnonGee.Core.Geometry2D;
using AnonGee.Core.Inp;

namespace AnonGee.Core.Tests.Inp;

/// <summary>Levels, sections and keys planned from an .inp model, for both tools.</summary>
public sealed class InpPlanTests
{
    private static readonly int[] Numbers = [1, 2, 3, 4, 11, 12, 13, 21, 102];

    private static InpPlan Plan(InpBuildOptions options) => InpPlan.From(InpParser.Parse(InpParserTests.Sample), options);

    [Fact]
    public void Levels_are_named_from_the_bottom()
    {
        var naming = InpLevelNaming.Default;
        Assert.Equal("00 0TH LVL.", naming.NameAt(0));
        Assert.Equal("01 1ST LVL.", naming.NameAt(1));
        Assert.Equal("12 12TH LVL.", naming.NameAt(12));
        Assert.Equal(["00 0TH LVL.", "01 1ST LVL."], Plan(InpBuildOptions.BimGeneration(naming)).Levels.Select(l => l.Name));
    }

    [Fact]
    public void A_prefix_that_is_not_a_number_repeats()
    {
        Assert.Equal("L 1ST", new InpLevelNaming("L", "", "", " ").NameAt(0));
    }

    [Fact]
    public void Ordinals_follow_english()
    {
        Assert.Equal(["1ST", "2ND", "3RD", "4TH", "11TH", "12TH", "13TH", "21ST", "102ND"], Numbers.Select(InpLevelNaming.Ordinal));
        Assert.Equal(0, InpLevelNaming.LeadingNumber("0TH"));
        Assert.Equal(1, InpLevelNaming.LeadingNumber("G"));
    }

    [Fact]
    public void Column_sections_and_type_names_follow_each_tool()
    {
        var bim = Plan(InpBuildOptions.BimGeneration(InpLevelNaming.Default)).Columns[0];
        Assert.Equal((300L, 600L), (bim.WidthMm, bim.DepthMm));
        Assert.Equal("300 X 600", bim.TypeName);
        Assert.Equal(new Point2(150, 300), bim.CentreMm);
        Assert.Equal("C1 @0.0m", bim.Key);
        Assert.Equal("300x600mm", Plan(InpBuildOptions.Framewin(InpLevelNaming.Default)).Columns[0].TypeName);
    }

    [Fact]
    public void A_beam_runs_between_its_short_side_midpoints()
    {
        var beam = Plan(InpBuildOptions.BimGeneration(InpLevelNaming.Default)).Beams.Single();
        Assert.Equal(230L, beam.WidthMm);
        Assert.Equal(600L, beam.DepthMm);
        Assert.Equal(3000L, beam.TopMm);
        Assert.Equal(5000.0, Math.Abs(beam.EndMm.X - beam.StartMm.X), 3);
        Assert.Equal("01 1ST LVL. B1 @3.0m", beam.Key);
    }

    [Fact]
    public void Framewin_never_builds_a_slab_thinner_than_125()
    {
        Assert.Equal(150L, Plan(InpBuildOptions.BimGeneration(InpLevelNaming.Default)).Slabs[0].ThicknessMm);
        var thin = InpParser.Parse(["Slabs", "S1", "3.0", "0,0,2.95", "1,0,2.95", "1,1,2.95", "0,1,2.95"]);
        var slab = InpPlan.From(thin, InpBuildOptions.Framewin(InpLevelNaming.Default)).Slabs.Single();
        Assert.Equal(125L, slab.ThicknessMm);
        Assert.Equal("125mm RCC SLAB", slab.TypeName);
    }

    [Fact]
    public void A_beam_with_no_length_is_skipped_with_a_note()
    {
        var model = InpParser.Parse(["Beams", "B9", "3", "0,0,2.4", "0,0,2.4", "0,0,2.4", "0,0,2.4"]);
        var plan = InpPlan.From(model, InpBuildOptions.BimGeneration(InpLevelNaming.Default));
        Assert.Empty(plan.Beams);
        Assert.Contains(plan.Notes, n => n.Contains("B9", StringComparison.Ordinal));
    }

    [Fact]
    public void A_slab_edge_stops_at_the_face_of_its_beam()
    {
        IReadOnlyList<Point2> corners = [new(0, 0), new(5000, 0), new(5000, 4000), new(0, 4000)];
        var beams = new[] { new InsetBeam(new Point2(0, 0), new Point2(5000, 0), 3000, 230) };
        var inset = InpPlan.InsetToBeams(corners, 3000, beams)!;
        Assert.Equal(115.0, inset.Min(c => c.Y));
        Assert.Equal(0.0, inset.Min(c => c.X));
    }

    [Fact]
    public void A_beam_at_another_storey_does_not_move_the_edge()
    {
        IReadOnlyList<Point2> corners = [new(0, 0), new(5000, 0), new(5000, 4000), new(0, 4000)];
        var beams = new[] { new InsetBeam(new Point2(0, 0), new Point2(5000, 0), 6000, 230) };
        Assert.Equal(0.0, InpPlan.InsetToBeams(corners, 3000, beams)!.Min(c => c.Y));
    }

    [Fact]
    public void Millimetres_round_half_to_even()
    {
        Assert.Equal(2L, InpPlan.Mm(0.0025));
        Assert.Equal(300L, InpPlan.Mm(0.3));
    }
}
