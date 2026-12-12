using System.Windows;
using AnonGee.UI.Windows;

namespace AnonGee.UI.Tests;

/// <summary>A remembered window place is used only when it is still sensible.</summary>
public class WindowPlacementTests
{
    private static readonly Rect Screen = new(0, 0, 1920, 1040);
    private static readonly Size Minimum = new(600, 400);

    [Fact]
    public void A_place_on_screen_and_big_enough_is_used() =>
        Assert.True(WindowPlacement.Fits(new Rect(1100, 100, 760, 520), Screen, Minimum));

    [Fact]
    public void A_place_on_a_screen_that_is_gone_is_not_used() =>
        Assert.False(WindowPlacement.Fits(new Rect(2500, 100, 760, 520), Screen, Minimum));

    [Fact]
    public void A_title_bar_above_the_screen_is_not_used() =>
        Assert.False(WindowPlacement.Fits(new Rect(100, -200, 760, 520), Screen, Minimum));

    [Fact]
    public void A_size_below_the_minimum_is_not_used() =>
        Assert.False(WindowPlacement.Fits(new Rect(100, 100, 300, 200), Screen, Minimum));

    [Fact]
    public void A_size_bigger_than_the_screen_is_not_used() =>
        Assert.False(WindowPlacement.Fits(new Rect(0, 0, 2400, 1300), Screen, Minimum));

    [Fact]
    public void Workspace_takes_about_a_fifth_of_a_full_hd_screen()
    {
        var size = WindowKinds.SizeFor(WindowKind.Workspace, new Size(1920, 1040));
        Assert.InRange(size.Width * size.Height / (1920.0 * 1040), 0.15, 0.25);
    }
}
