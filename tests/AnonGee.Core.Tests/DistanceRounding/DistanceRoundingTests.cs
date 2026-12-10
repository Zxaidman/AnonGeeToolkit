using AnonGee.Core.DistanceRounding;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Units;

namespace AnonGee.Core.Tests.DistanceRounding;

public sealed class DistanceRoundingTests
{
    private static double Ft(double mm) => Length.MmToFeet(mm);

    [Theory]
    [InlineData(1232.4, 1230.0)]
    [InlineData(1232.5, 1235.0)] // half up, never banker's rounding
    [InlineData(1237.4, 1235.0)]
    [InlineData(2.5, 5.0)]
    public void Rounds_to_the_nearest_multiple(double value, double expected) =>
        Assert.Equal(expected, new DistanceRoundingSettings { Increment = 5 }.RoundTarget(value), 9);

    [Theory]
    [InlineData(1.2345, 3, 1.235)]
    [InlineData(1.25, 1, 1.3)]
    [InlineData(1234.5, 0, 1235.0)]
    public void Rounds_to_decimal_places(double value, int decimals, double expected) =>
        Assert.Equal(expected, new DistanceRoundingSettings { Mode = RoundingMode.DecimalPlaces, Decimals = decimals }.RoundTarget(value), 9);

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(-1, 0, 0)]
    [InlineData(0, -1, 90)]
    [InlineData(-1, -1, 45)]
    public void Folds_directions_to_half_a_turn(double x, double y, double expected) =>
        Assert.Equal(expected, PlanDirection.AngleOf(x, y), 9);

    [Fact]
    public void Direction_delta_wraps_at_180() => Assert.Equal(2.0, PlanDirection.Delta(1, 179), 9);

    [Fact]
    public void Groups_parallel_elements_and_columns_join_both_groups()
    {
        DirectedElement[] elements =
        [
            new(1, [new Point2(0, 1)]), // wall along X: normal +Y
            new(2, [new Point2(0, -1)]), // parallel wall, opposite normal
            new(3, [new Point2(1, 0)]), // wall along Y
            new(4, [new Point2(1, 0), new Point2(0, 1)]), // rectangular column
            new(5, [new Point2(Math.Cos(0.004), Math.Sin(0.004))]), // 0.23 deg off: within 0.5 deg
        ];

        var groups = DirectionGrouper.Build(elements, 0.5);

        Assert.Equal(2, groups.Count);
        Assert.Equal([1L, 2L, 4L], groups.Single(g => Math.Abs(g.Angle - 90) < 1e-6).MemberIds);
        Assert.Equal([3L, 4L, 5L], groups.Single(g => g.Angle < 1).MemberIds);
        Assert.Equal("90.00 deg", groups.Single(g => Math.Abs(g.Angle - 90) < 1e-6).Label);
    }

    [Fact]
    public void Largest_group_comes_first()
    {
        DirectedElement[] elements = [new(1, [new Point2(1, 0)]), new(2, [new Point2(0, 1)]), new(3, [new Point2(0, 1)])];

        var groups = DirectionGrouper.Build(elements, 0.5);

        Assert.Equal(2, groups[0].MemberIds.Count);
    }

    [Fact]
    public void Joined_elements_form_clusters_and_outside_joins_open_them()
    {
        var joins = new Dictionary<long, long[]>
        {
            [10] = [11],
            [11] = [10, 12],
            [12] = [11, 99], // 99 is not selected
            [13] = [],
        };

        var clusters = JoinClusters.Build([10, 11, 12, 13], id => joins[id]);

        Assert.Equal(2, clusters.Clusters.Count);
        Assert.Equal([10L, 11L, 12L], clusters.Clusters[0]);
        Assert.Equal(0, clusters.ClusterOf(12));
        Assert.True(clusters.IsSet(0));
        Assert.False(clusters.IsSet(1));
        Assert.Contains(0, clusters.Open);
        Assert.Equal("set 0!", clusters.Describe(0));
        Assert.Equal("-", clusters.Describe(1));
        Assert.Equal(-1, clusters.ClusterOf(99));
    }

    [Fact]
    public void Centre_to_centre_off_by_a_little_is_a_fix()
    {
        var settings = new DistanceRoundingSettings();

        var row = DistanceCheck.Measure(1, "Walls", 0, 0, AxisSpan.At(0), AxisSpan.At(Ft(1232.4)), settings);

        Assert.Equal(DistanceStatus.Fix, row.Status);
        Assert.Equal(1232.4, row.CurrentMm, 6);
        Assert.Equal(1230.0, row.TargetMm, 6);
        Assert.Equal(-2.4, row.DeltaMm, 6);
        Assert.Equal(1, row.Side);
        Assert.Equal("-2.400", row.DeltaText);
    }

    [Fact]
    public void A_shift_beyond_the_maximum_is_only_reviewed()
    {
        var settings = new DistanceRoundingSettings { Increment = 10, MaxShiftMm = 2 };

        var row = DistanceCheck.Measure(1, "Walls", 0, 0, AxisSpan.At(0), AxisSpan.At(Ft(-1234)), settings);

        Assert.Equal(DistanceStatus.Review, row.Status);
        Assert.Equal(-1, row.Side);
        Assert.Equal("REVIEW - beyond max shift", row.StatusText);
    }

    [Fact]
    public void Already_rounded_distances_are_ok()
    {
        var row = DistanceCheck.Measure(1, "Walls", 0, 0, AxisSpan.At(0), AxisSpan.At(Ft(1235.01)), new DistanceRoundingSettings());

        Assert.Equal(DistanceStatus.Ok, row.Status);
    }

    [Fact]
    public void Face_to_face_measures_the_gap_and_reports_touching_pairs()
    {
        var settings = new DistanceRoundingSettings { Reference = DistanceReference.FaceToFace };
        var datum = new AxisSpan(Ft(-100), Ft(100), 0);

        var gap = DistanceCheck.Measure(1, "Columns", 0, 0, datum, new AxisSpan(Ft(1102.3), Ft(1302.3), Ft(1202.3)), settings);
        var touching = DistanceCheck.Measure(2, "Columns", 0, 1, datum, new AxisSpan(Ft(100.5), Ft(300), Ft(200)), settings);
        var below = DistanceCheck.Measure(3, "Columns", 0, 2, datum, new AxisSpan(Ft(-1300), Ft(-1102.3), Ft(-1200)), settings);

        Assert.Equal(1002.3, gap.CurrentMm, 6);
        Assert.Equal(1000.0, gap.TargetMm, 6);
        Assert.Equal(DistanceStatus.Touching, touching.Status);
        Assert.Equal("-", touching.TargetText);
        Assert.Equal(1002.3, below.CurrentMm, 6);
        Assert.Equal(-1, below.Side);
    }

    [Fact]
    public void Single_moves_along_the_group_axis_towards_the_target()
    {
        var groups = new[] { new DirectionGroup(0, [1]) };
        var clusters = JoinClusters.Build([1], _ => []);
        var row = DistanceCheck.Measure(1, "Walls", 0, 0, AxisSpan.At(0), AxisSpan.At(Ft(-1232.4)), new DistanceRoundingSettings());

        var action = Assert.Single(CorrectionPlanner.Plan([row], clusters, groups));

        Assert.False(action.IsSet);
        Assert.Equal([1L], action.MemberIds);
        // On the negative side, shrinking the distance by 2.4 mm moves the element +X.
        Assert.Equal(Ft(2.4), action.Vector.X, 9);
        Assert.Equal(0.0, action.Vector.Y, 9);
        Assert.Same(row, action.Row);
    }

    [Fact]
    public void Joined_set_moves_rigidly_by_the_nearest_member_per_group()
    {
        var groups = new[] { new DirectionGroup(0, [1, 2, 3]), new DirectionGroup(90, [3]) };
        var clusters = JoinClusters.Build([1, 2, 3], id => id switch { 1 => [2], 2 => [1, 3], _ => [2] });
        var settings = new DistanceRoundingSettings();
        DistanceRow[] rows =
        [
            DistanceCheck.Measure(1, "Walls", 0, 0, AxisSpan.At(0), AxisSpan.At(Ft(1001)), settings), // controls X: -1
            DistanceCheck.Measure(2, "Walls", 0, 0, AxisSpan.At(0), AxisSpan.At(Ft(3002)), settings),
            DistanceCheck.Measure(3, "Walls", 1, 0, AxisSpan.At(0), AxisSpan.At(Ft(2003)), settings), // controls Y: +2
        ];

        var action = Assert.Single(CorrectionPlanner.Plan(rows, clusters, groups));

        Assert.True(action.IsSet);
        Assert.Equal([1L, 2L, 3L], action.MemberIds);
        Assert.Equal(Ft(-1), action.Vector.X, 9);
        Assert.Equal(Ft(2), action.Vector.Y, 9);
        Assert.StartsWith("SET 0 ", action.Text, StringComparison.Ordinal);
        Assert.Contains("spread 1.000", action.Text, StringComparison.Ordinal);
    }
}
