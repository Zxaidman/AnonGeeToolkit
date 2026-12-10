using AnonGee.Core.Filters;

namespace AnonGee.Core.Tests.Filters;

// Ported from tests/test_filterpane_ui.py (the layout rules; the XAML checks have no C# counterpart).
public class PaneLayoutTests
{
    [Theory]
    [InlineData(1600, 60, false)]
    [InlineData(300, 900, true)]
    [InlineData(420, 60, true)]
    [InlineData(421, 60, false)]
    [InlineData(500, 600, true)]
    [InlineData(0, 0, false)]
    [InlineData(-1, 300, false)]
    public void A_strip_runs_across_and_a_column_stacks(double width, double height, bool vertical) =>
        Assert.Equal(vertical, PaneLayout.WantsVertical(width, height));

    [Theory]
    [InlineData(-120, 0, 120)]
    [InlineData(120, 240, 120)]
    [InlineData(120, 60, 0)]
    [InlineData(120, 0, 0)]
    public void The_wheel_moves_one_step_and_never_before_the_start(int delta, double offset, double expected) =>
        Assert.Equal(expected, PaneLayout.Scroll(delta, offset));
}
