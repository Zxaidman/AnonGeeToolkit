using AnonGee.Core.Inp;

namespace AnonGee.Core.Tests.Inp;

/// <summary>The one .inp reader both BIM Generation and FramewinToBIM now use.</summary>
public sealed class InpParserTests
{
    internal static readonly string[] Sample =
    [
        "* PLANWIN export",
        "Columns",
        "2",
        "C1",
        "3.0",
        "0,0,0",
        "0.3,0,0",
        "0.3,0.6,0",
        "0,0.6,0",
        "C2",
        "-3.0",
        "5,0,0",
        "5.3,0,0",
        "5.3,0.6,0",
        "5,0.6,0",
        "----------",
        "Beams",
        "1",
        "B1",
        "3.0",
        "0.15,0,2.4",
        "5.15,0,2.4",
        "5.15,0.23,2.4",
        "0.15,0.23,2.4",
        "Slabs",
        "S1",
        "3.0",
        "0,0,2.85",
        "5,0,2.85",
        "5,4,2.85",
        "0,4,2.85",
        "Walls",
    ];

    [Fact]
    public void Every_section_is_read()
    {
        var model = InpParser.Parse(Sample);
        Assert.Equal(["C1", "C2"], model.Columns.Select(c => c.Name));
        Assert.Equal(["B1"], model.Beams.Select(b => b.Name));
        Assert.Equal(["S1"], model.Slabs.Select(s => s.Name));
        Assert.False(model.IsEmpty);
    }

    [Fact]
    public void A_column_height_is_taken_as_its_absolute_value()
    {
        var model = InpParser.Parse(Sample);
        Assert.Equal(0.0, model.Columns[1].BottomM);
        Assert.Equal(3.0, model.Columns[1].TopM);
    }

    [Fact]
    public void A_slab_is_as_thick_as_its_top_above_its_lowest_corner()
    {
        var slab = InpParser.Parse(Sample).Slabs.Single();
        Assert.Equal(3.0, slab.TopM);
        Assert.Equal(2.85, slab.BottomM);
    }

    [Fact]
    public void A_block_without_four_corners_is_dropped()
    {
        var model = InpParser.Parse(["Columns", "C1", "3.0", "0,0,0", "1,0,0", "1,1,0", "Beams"]);
        Assert.Empty(model.Columns);
        Assert.True(model.IsEmpty);
    }

    [Fact]
    public void A_name_without_a_number_is_not_a_block()
    {
        var model = InpParser.Parse(["Columns", "stray text", "C1", "3", "0,0,0", "1,0,0", "1,1,0", "0,1,0"]);
        Assert.Equal(["C1"], model.Columns.Select(c => c.Name));
    }

    [Fact]
    public void Comments_between_corners_are_passed_over()
    {
        var model = InpParser.Parse(["Columns", "C1", "3", "0,0,0", "# note", "1,0,0", "1,1,0", "0,1,0"]);
        Assert.Single(model.Columns);
    }

    [Fact]
    public void Elevations_are_every_base_top_and_slab_top_once()
    {
        Assert.Equal([0.0, 3.0], InpParser.Parse(Sample).Elevations());
    }

    [Fact]
    public void Points_read_invariantly()
    {
        Assert.True(InpParser.TryPoint("1.5, -2.25, 3", out var point));
        Assert.Equal(-2.25, point.Y);
        Assert.False(InpParser.TryPoint("1,2", out _));
        Assert.True(InpParser.IsComment("* x"));
    }
}
