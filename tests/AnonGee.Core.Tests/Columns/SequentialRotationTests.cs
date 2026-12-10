using AnonGee.Core.Columns;

namespace AnonGee.Core.Tests.Columns;

public sealed class SequentialRotationTests
{
    [Fact]
    public void Step_is_a_full_turn_divided_by_the_count()
    {
        Assert.Equal(90.0, SequentialRotation.StepDegrees(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => SequentialRotation.StepDegrees(0));
    }

    [Fact]
    public void Sorts_by_y_then_x_and_turns_the_nth_column_n_steps()
    {
        var points = new Dictionary<string, (double X, double Y)?>
        {
            ["top-left"] = (0, 10),
            ["bottom-right"] = (10, 0),
            ["bottom-left"] = (0, 0),
            ["top-right"] = (10, 10),
        };

        var plan = SequentialRotation.Plan(points.Keys, k => points[k]);

        Assert.Equal(["bottom-left", "bottom-right", "top-left", "top-right"], plan.Select(s => s.Item));
        Assert.Equal([90.0, 180.0, 270.0, 360.0], plan.Select(s => s.AngleDegrees));
    }

    [Fact]
    public void Coordinate_noise_below_the_rounding_does_not_reorder_a_row()
    {
        var points = new Dictionary<string, (double X, double Y)?>
        {
            ["b"] = (5, 0.0001),
            ["a"] = (1, 0.0003),
        };

        var plan = SequentialRotation.Plan(points.Keys, k => points[k]);

        Assert.Equal(["a", "b"], plan.Select(s => s.Item));
    }

    [Fact]
    public void Items_without_a_location_sort_as_origin()
    {
        var points = new Dictionary<string, (double X, double Y)?> { ["far"] = (5, 5), ["none"] = null };

        Assert.Equal(["none", "far"], SequentialRotation.Plan(points.Keys, k => points[k]).Select(s => s.Item));
        Assert.Empty(SequentialRotation.Plan(Array.Empty<string>(), _ => null));
    }
}
