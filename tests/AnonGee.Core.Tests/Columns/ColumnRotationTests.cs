using AnonGee.Core.Columns;

namespace AnonGee.Core.Tests.Columns;

public sealed class ColumnRotationTests
{
    private static readonly ColumnState[] Columns =
    [
        new(1, 0, 0, 0),
        new(2, 10, 0, 90),
        new(3, 0, 10, 350),
    ];

    [Fact]
    public void Turn_by_adds_the_same_angle_to_every_column()
    {
        var plan = ColumnRotation.Plan(Columns, RotationMode.TurnBy, 45);

        Assert.Equal([45.0, 135.0, 35.0], plan.Select(t => t.ToDegrees));
        Assert.All(plan, t => Assert.Equal(45.0, t.TurnDegrees));
    }

    [Fact]
    public void Set_to_takes_the_shortest_way_and_leaves_columns_already_there()
    {
        var plan = ColumnRotation.Plan(Columns, RotationMode.SetTo, 0);

        Assert.True(plan[0].IsUnchanged);
        Assert.Equal(-90.0, plan[1].TurnDegrees, 6);
        Assert.Equal(10.0, plan[2].TurnDegrees, 6);
        Assert.All(plan, t => Assert.Equal(0.0, t.ToDegrees, 6));
    }

    [Fact]
    public void Step_keeps_the_original_row_by_row_rule()
    {
        var plan = ColumnRotation.Plan(Columns, RotationMode.Step, 999);

        // Sorted by Y then X: 1 (0,0), 2 (10,0), 3 (0,10); step 120°.
        Assert.Equal([1L, 2L, 3L], plan.Select(t => t.Id));
        Assert.Equal(120.0, plan[0].TurnDegrees, 6);
        Assert.Equal(240.0, plan[1].TurnDegrees, 6);
        Assert.True(plan[2].IsUnchanged); // A full turn changes nothing.
    }

    [Fact]
    public void Columns_without_a_location_are_left_out()
    {
        var plan = ColumnRotation.Plan([new ColumnState(9, null, null, 0)], RotationMode.TurnBy, 10);
        Assert.Empty(plan);
    }

    [Fact]
    public void A_non_number_angle_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ColumnRotation.Plan(Columns, RotationMode.TurnBy, double.NaN));
    }
}
