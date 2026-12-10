using AnonGee.Core.Text;

namespace AnonGee.Core.Tests;

public sealed class NaturalComparerTests
{
    [Fact]
    public void Orders_numbers_by_value_and_ignores_case()
    {
        string[] names = ["Level 10", "level 2", "Level 1", "B1", "a", "Level 02"];
        var sorted = names.OrderBy(n => n, NaturalComparer.Instance).ToArray();
        Assert.Equal(["a", "B1", "Level 1", "level 2", "Level 02", "Level 10"], sorted);
    }

    [Fact]
    public void Handles_nulls_and_prefixes()
    {
        Assert.True(NaturalComparer.Instance.Compare(null, "x") < 0);
        Assert.True(NaturalComparer.Instance.Compare("ab", "abc") < 0);
        Assert.Equal(0, NaturalComparer.Instance.Compare("Abc", "aBC"));
    }
}
