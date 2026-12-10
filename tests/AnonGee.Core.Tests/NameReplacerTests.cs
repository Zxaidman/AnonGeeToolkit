using AnonGee.Core.Text;

namespace AnonGee.Core.Tests;

public class NameReplacerTests
{
    [Theory]
    [InlineData("Hidden Lines", "hidden", "Dashed", false, "Dashed Lines", true)]
    [InlineData("Hidden Lines", "hidden", "Dashed", true, "Hidden Lines", false)]
    [InlineData("AA-aa-Aa", "a", "b", false, "bb-bb-bb", true)]
    [InlineData("AA-aa-Aa", "a", "b", true, "AA-bb-Ab", true)]
    [InlineData("Beam (old)", "(old)", "", true, "Beam ", true)]
    [InlineData("Wall*", "*", "+", true, "Wall+", true)]
    public void Replaces_every_occurrence(string text, string find, string repl, bool matchCase, string expected, bool changed)
    {
        var (result, didChange) = NameReplacer.Replace(text, find, repl, matchCase);

        Assert.Equal(expected, result);
        Assert.Equal(changed, didChange);
    }

    [Fact]
    public void Empty_find_changes_nothing()
    {
        Assert.Equal(("Name", false), NameReplacer.Replace("Name", "", "x", matchCase: false));
    }

    [Theory]
    [InlineData("Solid Fill", "solid", false, true)]
    [InlineData("Solid Fill", "solid", true, false)]
    [InlineData("Solid Fill", "", false, false)]
    public void Matches_respects_case(string text, string find, bool matchCase, bool expected)
    {
        Assert.Equal(expected, NameReplacer.Matches(text, find, matchCase));
    }
}
