using AnonGee.Core.Product;

namespace AnonGee.Core.Tests.Product;

public class ProductVersionTests
{
    private const string Commit = "ff946f4c90dcd949658bd3bfb071b3ece44cd580";

    [Theory]
    [InlineData("3.2.0+" + Commit, "3.2.0", "ff946f4", false)]
    [InlineData("3.3.0-alpha.2+" + Commit, "3.3.0-alpha.2", "ff946f4", true)]
    [InlineData("3.0.0-alpha.1+pr.27." + Commit, "3.0.0-alpha.1", "pr.27.ff946f4", true)]
    [InlineData("3.2.0", "3.2.0", "", false)]
    public void Reads_what_the_build_wrote(string text, string number, string build, bool isPreRelease) =>
        Assert.Equal(new ProductVersion(text, number, build, isPreRelease), ProductVersion.Parse(text));

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void A_missing_version_reads_unknown(string? text) =>
        Assert.Equal(new ProductVersion("unknown", "unknown", string.Empty, false), ProductVersion.Parse(text));
}
