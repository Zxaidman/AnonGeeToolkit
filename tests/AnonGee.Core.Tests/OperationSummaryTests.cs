using AnonGee.Core.Results;
using AnonGee.Core.Text;

namespace AnonGee.Core.Tests;

public class OperationSummaryTests
{
    [Theory]
    [InlineData(1, 0, "Deleted 1 line style")]
    [InlineData(4, 0, "Deleted 4 line styles")]
    [InlineData(3, 2, "Deleted 3 line styles (2 skipped: locked or in use)")]
    public void Describes_the_outcome(int done, int skipped, string expected)
    {
        Assert.Equal(expected, new OperationSummary(done, skipped).Describe("Deleted", "line style", "locked or in use"));
    }

    [Fact]
    public void Plural_adds_s_except_for_one()
    {
        Assert.Equal("0 fill patterns", Plural.Of(0, "fill pattern"));
        Assert.Equal("1 fill pattern", Plural.Of(1, "fill pattern"));
        Assert.Equal("2 matches", Plural.Of(2, "match", "matches"));
    }
}
