using AnonGee.Core.Rebar;

namespace AnonGee.Core.Tests.Rebar;

public sealed class BarScheduleTests
{
    private static RawBar Bar(long id, string member = "B3", string level = "Level 1", int dia = 12, string? mark = null,
        int length = 2400, int count = 4, string shape = "M_Rebar Shape 11", string type = "Beam") => new()
        {
            ElementId = id,
            BarMark = mark,
            MemberName = member,
            MemberType = type,
            FloorLevel = level,
            DiameterMm = dia,
            ShapeName = shape,
            Dimensions = new Dictionary<string, int> { ["A"] = 2000, ["B"] = 424 },
            CuttingLengthMm = length,
            NumberOfBars = count,
        };

    [Theory]
    [InlineData("B3", "B3")]
    [InlineData("Beam BM-12", "BM12")]
    [InlineData("CB 4", "CB4")]
    [InlineData("Footing FTG12x", "FTG12")]
    [InlineData("Grid A/1-2", "GRIDA")]
    [InlineData("--", "XX")]
    [InlineData("b12 top", "B12")]
    public void Member_prefix_matches_the_python_tool(string member, string expected) =>
        Assert.Equal(expected, AutoMarkGenerator.MemberPrefix(member));

    [Fact]
    public void Auto_marks_number_per_prefix_and_diameter()
    {
        var marks = new AutoMarkGenerator();
        Assert.Equal("B3-T12-01", marks.GetOrCreate(1, "B3", 12));
        Assert.Equal("B3-T12-02", marks.GetOrCreate(2, "B3", 12));
        Assert.Equal("B3-T16-01", marks.GetOrCreate(3, "B3", 16));
        Assert.Equal("B3-T12-01", marks.GetOrCreate(1, "B3", 12));
        marks.Reset();
        Assert.Equal("B3-T12-01", marks.GetOrCreate(9, "B3", 12));
    }

    [Fact]
    public void Builds_records_with_lengths_and_weights()
    {
        var schedule = BarScheduleBuilder.Build([Bar(1, mark: " M1 ")], RebarStandards.IS);
        var r = Assert.Single(schedule.Records);
        Assert.Equal("M1", r.BarMark);
        Assert.Equal("11", r.ShapeCode);
        Assert.Equal("T12", r.BarTypeName);
        Assert.Equal(9600, r.TotalLengthMm);
        Assert.Equal(0.888, r.UnitWeightKgPerM);
        Assert.Equal(8.525, r.TotalWeightKg); // 9.6 m × 0.888 = 8.5248
        Assert.Equal(24, r.BendDeductionMm);
        Assert.Equal(48, r.BendDiameterMm);
        Assert.Equal("IS", r.Standard);
        Assert.Contains("L = 2000 + 424 - 24 mm", r.Formula, StringComparison.Ordinal);
        Assert.Empty(schedule.Warnings);
    }

    [Fact]
    public void Filters_before_marking_so_numbers_have_no_gaps()
    {
        var bars = new[] { Bar(1, level: "Level 2"), Bar(2), Bar(3, dia: 16), Bar(4) };
        var filter = new BarFilter(Levels: new HashSet<string> { "Level 1" }, Diameters: new HashSet<int> { 12 });
        var schedule = BarScheduleBuilder.Build(bars, RebarStandards.IS, filter);
        Assert.Equal(["B3-T12-01", "B3-T12-02"], schedule.Records.Select(r => r.BarMark));
        Assert.Equal([2L, 4L], schedule.Records.Select(r => r.ElementId));
    }

    [Fact]
    public void Empty_filter_sets_keep_everything()
    {
        var filter = new BarFilter(new HashSet<string>(), new HashSet<string>(), new HashSet<int>());
        Assert.Equal(2, BarScheduleBuilder.Build([Bar(1), Bar(2, type: "Slab")], RebarStandards.BS, filter).Records.Count);
    }

    [Fact]
    public void Warns_about_zero_cutting_length()
    {
        var schedule = BarScheduleBuilder.Build([Bar(1, length: 0)], RebarStandards.IS);
        Assert.Equal("⚠ B3-T12-01 (B3): cutting length = 0", Assert.Single(schedule.Warnings));
    }

    [Fact]
    public void Revision_hash_matches_the_python_tool()
    {
        // Hashes computed by core/bar_record.py for the same values.
        var r = BarScheduleBuilder.Build([Bar(123, mark: "B3-T12-01") with
        {
            Dimensions = new Dictionary<string, int> { ["B"] = 200, ["A"] = 350 },
            BarDetail = "Détail \"x\"",
        }], RebarStandards.IS).Records[0];
        Assert.Equal("b159190fe8134e8219b4499812c4a235", r.RevisionHash);

        var straight = BarScheduleBuilder.Build([new RawBar
        {
            ElementId = 5, BarMark = "M1", MemberName = "C1", MemberType = "Column", FloorLevel = "L2",
            DiameterMm = 16, ShapeName = "M_00", CuttingLengthMm = 3000, NumberOfBars = 1,
        }], RebarStandards.IS).Records[0];
        Assert.Equal("7f3b79786041296c5b88fca17ef51dd9", straight.RevisionHash);
    }

    [Fact]
    public void Best_parameter_prefers_full_coverage_then_most_hits()
    {
        var hits = new Dictionary<string, int> { ["Mark"] = 3, ["Bar Mark"] = 10, ["Rebar Mark"] = 7 };
        Assert.Equal("Bar Mark", ParameterChoice.Best(["Mark", "Bar Mark", "Rebar Mark"], 10, n => hits[n]));
        Assert.Equal("Rebar Mark", ParameterChoice.Best(["Mark", "Rebar Mark"], 10, n => hits[n]));
        Assert.Equal("A", ParameterChoice.Best(["A", "B"], 10, _ => 0));
        Assert.Null(ParameterChoice.Best([], 10, _ => 0));
    }

    [Fact]
    public void Parameter_lists_parse_and_join()
    {
        Assert.Equal(["Mark", "Bar Mark", "Rebar Mark"], ParameterChoice.ParseList("Mark, Bar Mark ,, Rebar Mark"));
        Assert.Empty(ParameterChoice.ParseList(null));
        Assert.Equal("Mark, Bar Mark", ParameterChoice.JoinList(["Mark", "Bar Mark"]));
    }
}
