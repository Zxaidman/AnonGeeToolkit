using AnonGee.Core.Annotation;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Geometry3D;

namespace AnonGee.Core.Tests.Annotation;

public class TagArrangerTests
{
    // Three tags of different widths, scattered.
    private static readonly TagFootprint A = new(1, new ViewRectangle(0, 10, 4, 12));
    private static readonly TagFootprint B = new(2, new ViewRectangle(3, 4, 9, 6));
    private static readonly TagFootprint C = new(3, new ViewRectangle(-1, 0, 1, 2));
    private static readonly TagFootprint[] Tags = [A, B, C];

    private static Dictionary<long, Point2> Moves(ArrangeMode mode, double gap = 0, IReadOnlyList<TagFootprint>? tags = null) =>
        TagArranger.Plan(tags ?? Tags, mode, gap).ToDictionary(m => m.Id, m => m.Delta);

    private static ViewRectangle After(TagFootprint tag, Dictionary<long, Point2> moves) =>
        moves.TryGetValue(tag.Id, out var d) ? tag.Bounds.Offset(d.X, d.Y) : tag.Bounds;

    [Fact]
    public void Align_left_lines_up_left_edges_on_the_leftmost()
    {
        var moves = Moves(ArrangeMode.AlignLeft);
        Assert.All(Tags, t => Assert.Equal(-1, After(t, moves).MinU, 9));
        Assert.DoesNotContain(3L, moves.Keys); // C is already there.
        Assert.All(moves.Values, d => Assert.Equal(0, d.Y));
    }

    [Fact]
    public void Align_right_and_top_and_bottom_use_the_outermost_edge()
    {
        var right = Moves(ArrangeMode.AlignRight);
        Assert.All(Tags, t => Assert.Equal(9, After(t, right).MaxU, 9));
        var top = Moves(ArrangeMode.AlignTop);
        Assert.All(Tags, t => Assert.Equal(12, After(t, top).MaxV, 9));
        var bottom = Moves(ArrangeMode.AlignBottom);
        Assert.All(Tags, t => Assert.Equal(0, After(t, bottom).MinV, 9));
    }

    [Fact]
    public void Align_centre_and_middle_use_the_mean()
    {
        var centre = Moves(ArrangeMode.AlignCenter);
        var mean = (2 + 6 + 0) / 3.0;
        Assert.All(Tags, t => Assert.Equal(mean, After(t, centre).Center.U, 9));
        var middle = Moves(ArrangeMode.AlignMiddle);
        Assert.All(Tags, t => Assert.Equal((11 + 5 + 1) / 3.0, After(t, middle).Center.V, 9));
    }

    [Fact]
    public void Distribute_across_gives_equal_gaps_and_keeps_the_ends()
    {
        TagFootprint[] row = [new(1, new ViewRectangle(0, 0, 2, 1)), new(2, new ViewRectangle(3, 0, 4, 1)), new(3, new ViewRectangle(10, 0, 13, 1))];
        var moves = Moves(ArrangeMode.DistributeHorizontally, tags: row);
        var after = row.Select(t => After(t, moves)).OrderBy(r => r.MinU).ToList();
        Assert.Equal(0, after[0].MinU, 9);
        Assert.Equal(13, after[2].MaxU, 9);
        Assert.Equal(after[1].MinU - after[0].MaxU, after[2].MinU - after[1].MaxU, 9);
        Assert.All(moves.Values, d => Assert.Equal(0, d.Y));
    }

    [Fact]
    public void Distribute_down_gives_equal_gaps_and_keeps_the_ends()
    {
        TagFootprint[] column = [new(1, new ViewRectangle(0, 20, 2, 22)), new(2, new ViewRectangle(0, 18, 2, 19)), new(3, new ViewRectangle(0, 0, 2, 3))];
        var moves = Moves(ArrangeMode.DistributeVertically, tags: column);
        var after = column.Select(t => After(t, moves)).OrderByDescending(r => r.MaxV).ToList();
        Assert.Equal(22, after[0].MaxV, 9);
        Assert.Equal(0, after[2].MinV, 9);
        Assert.Equal(after[0].MinV - after[1].MaxV, after[1].MinV - after[2].MaxV, 9);
    }

    [Fact]
    public void Distribute_overlapping_tags_spaces_their_centres_evenly()
    {
        TagFootprint[] crowded = [new(1, new ViewRectangle(0, 0, 10, 1)), new(2, new ViewRectangle(1, 0, 11, 1)), new(3, new ViewRectangle(4, 0, 14, 1))];
        var moves = Moves(ArrangeMode.DistributeHorizontally, tags: crowded);
        var centres = crowded.Select(t => After(t, moves).Center.U).OrderBy(x => x).ToList();
        Assert.Equal(centres[1] - centres[0], centres[2] - centres[1], 9);
        Assert.Equal(5, centres[0], 9);
        Assert.Equal(9, centres[2], 9);
    }

    [Fact]
    public void Stack_column_keeps_top_to_bottom_order_with_the_gap()
    {
        var moves = Moves(ArrangeMode.StackColumn, gap: 0.5);
        var a = After(A, moves);
        var b = After(B, moves);
        var c = After(C, moves);
        Assert.Equal(12, a.MaxV, 9);              // The top tag stays.
        Assert.Equal(a.MinV - 0.5, b.MaxV, 9);
        Assert.Equal(b.MinV - 0.5, c.MaxV, 9);
        Assert.All(new[] { a, b, c }, r => Assert.Equal(-1, r.MinU, 9));
    }

    [Fact]
    public void Stack_row_keeps_left_to_right_order_with_the_gap()
    {
        var moves = Moves(ArrangeMode.StackRow, gap: 1);
        var c = After(C, moves);
        var a = After(A, moves);
        var b = After(B, moves);
        Assert.Equal(-1, c.MinU, 9);
        Assert.Equal(c.MaxU + 1, a.MinU, 9);
        Assert.Equal(a.MaxU + 1, b.MinU, 9);
        Assert.All(new[] { a, b, c }, r => Assert.Equal(12, r.MaxV, 9));
    }

    [Fact]
    public void One_tag_or_none_gives_no_moves()
    {
        Assert.Empty(TagArranger.Plan([], ArrangeMode.AlignLeft));
        Assert.Empty(TagArranger.Plan([A], ArrangeMode.StackColumn, 1));
    }

    [Fact]
    public void Already_aligned_tags_give_no_moves() =>
        Assert.Empty(TagArranger.Plan([new(1, new ViewRectangle(0, 0, 1, 1)), new(2, new ViewRectangle(0, 5, 3, 6))], ArrangeMode.AlignLeft));

    [Fact]
    public void Negative_gap_is_rejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TagArranger.Plan(Tags, ArrangeMode.StackRow, -1));
}
