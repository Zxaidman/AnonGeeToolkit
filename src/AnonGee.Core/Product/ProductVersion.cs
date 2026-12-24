namespace AnonGee.Core.Product;

/// <summary>
/// The add-in's version, taken apart for people to read. The build writes it into every
/// assembly as <c>3.3.0-alpha.2+ff946f4…</c>: a semantic version, then the git commit.
/// </summary>
/// <param name="Full">The whole string, as the build wrote it.</param>
/// <param name="Number">The semantic version without the build part: <c>3.3.0-alpha.2</c>.</param>
/// <param name="Build">What it was built from, short: <c>ff946f4</c>, or <c>pr.27.ff946f4</c>. Empty when not known.</param>
/// <param name="IsPreRelease">True for alpha, beta and rc versions.</param>
public sealed record ProductVersion(string Full, string Number, string Build, bool IsPreRelease)
{
    private const int FullCommitLength = 40;
    private const int ShortCommitLength = 7;

    /// <summary>Reads an assembly's informational version. Never fails: a missing one reads "unknown".</summary>
    public static ProductVersion Parse(string? informationalVersion)
    {
        var full = string.IsNullOrWhiteSpace(informationalVersion) ? "unknown" : informationalVersion.Trim();
        var plus = full.IndexOf('+', StringComparison.Ordinal);
        var number = plus < 0 ? full : full[..plus];
        var build = plus < 0 ? string.Empty : string.Join('.', full[(plus + 1)..].Split('.').Select(Shorten));
        return new ProductVersion(full, number, build, number.Contains('-', StringComparison.Ordinal));
    }

    private static string Shorten(string part) =>
        part.Length == FullCommitLength && part.All(char.IsAsciiHexDigit) ? part[..ShortCommitLength] : part;
}
