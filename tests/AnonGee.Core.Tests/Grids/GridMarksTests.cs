using AnonGee.Core.Grids;

namespace AnonGee.Core.Tests.Grids;

public sealed class GridMarksTests
{
    // Lettered grids run along X at y = 0, 10; numbered grids run along Y at x = 0, 10.
    private static readonly GridLine2D[] Grids =
    [
        new("A", 0, 0, 100, 0),
        new("B", 0, 10, 100, 10),
        new("1", 0, 0, 0, 100),
        new("2", 10, 0, 10, 100),
    ];

    [Fact]
    public void A_crossing_gives_letter_then_number()
    {
        Assert.Equal("B-2", GridMarks.At(10.2, 9.9, Grids, 1.0));
        Assert.Equal("A-1", GridMarks.At(0, 0, Grids, 1.0));
    }

    [Fact]
    public void Beside_one_grid_gives_that_grid_only()
    {
        Assert.Equal("A", GridMarks.At(5, 0.5, Grids, 1.0));
    }

    [Fact]
    public void Far_from_every_grid_gives_nothing()
    {
        Assert.Equal(string.Empty, GridMarks.At(5, 5, Grids, 1.0));
    }

    [Fact]
    public void Two_parallel_grids_close_together_do_not_make_a_crossing()
    {
        GridLine2D[] close = [new("A", 0, 0, 100, 0), new("A.1", 0, 0.5, 100, 0.5)];
        Assert.Equal("A", GridMarks.At(5, 0.1, close, 1.0));
    }

    [Fact]
    public void A_degenerate_grid_is_ignored()
    {
        GridLine2D[] bad = [new("X", 1, 1, 1, 1)];
        Assert.Equal(string.Empty, GridMarks.At(1, 1, bad, 1.0));
    }
}
