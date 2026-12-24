using AnonGee.Core.Settings;

namespace AnonGee.Core.Tests;

public sealed class ToolChoicesTests
{
    private enum Mode
    {
        First,
        Second,
    }

    [Fact]
    public void Empty_choices_give_every_default()
    {
        var choices = new ToolChoices();
        Assert.True(choices.IsEmpty);
        Assert.Equal("x", choices.Text("Name", "x"));
        Assert.Equal(1.5, choices.Number("Factor", 1.5));
        Assert.Equal(3, choices.Whole("Step", 3));
        Assert.True(choices.Flag("On", true));
        Assert.Equal(Mode.Second, choices.Choice("Mode", Mode.Second));
        Assert.Empty(choices.List("Rows"));
    }

    [Fact]
    public void Values_round_trip_in_invariant_culture()
    {
        var choices = new ToolChoices();
        choices.Set("Factor", 1.25);
        choices.Set("Step", 10L);
        choices.Set("On", false);
        choices.Set("Mode", Mode.Second);
        choices.SetList("Rows", ["a\tb", "c"]);

        Assert.Equal("1.25", choices.Values["Factor"]);
        Assert.Equal(1.25, choices.Number("Factor", 0));
        Assert.Equal(10, choices.Whole("Step", 0));
        Assert.False(choices.Flag("On", true));
        Assert.Equal(Mode.Second, choices.Choice("Mode", Mode.First));
        Assert.Equal(["a\tb", "c"], choices.List("Rows"));
    }

    [Fact]
    public void Unreadable_or_retired_values_fall_back()
    {
        var choices = new ToolChoices();
        choices.Values["Factor"] = "abc";
        choices.Values["Mode"] = "Removed";
        choices.Values["Number"] = "7";
        Assert.Equal(2, choices.Number("Factor", 2));
        Assert.Equal(Mode.First, choices.Choice("Mode", Mode.First));
        Assert.Equal(Mode.First, choices.Choice("Number", Mode.First)); // A bare number is not a defined name.
    }

    [Fact]
    public void Null_removes_and_list_items_lose_line_breaks()
    {
        var choices = new ToolChoices();
        choices.Set("Name", "x");
        choices.Set("Name", null);
        Assert.True(choices.IsEmpty);

        choices.SetList("Rows", ["a\nb"]);
        Assert.Equal(["a b"], choices.List("Rows"));
    }
}
