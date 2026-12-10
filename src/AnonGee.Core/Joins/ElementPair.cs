using System.Globalization;

namespace AnonGee.Core.Joins;

/// <summary>
/// Two element ids joined to each other, stored lowest id first so (a, b) and (b, a) are the
/// same pair.
/// </summary>
/// <remarks>
/// Joins are symmetric, so the join tools key every pair once. That way a pair is never
/// unjoined, joined or reordered twice, even when both of its elements are selected
/// (pyRevit used <c>frozenset({id_a, id_b})</c> for the same reason).
/// </remarks>
public readonly record struct ElementPair
{
    /// <summary>Creates the pair; the order of the arguments does not matter.</summary>
    public ElementPair(long a, long b)
    {
        Low = Math.Min(a, b);
        High = Math.Max(a, b);
    }

    /// <summary>The smaller id.</summary>
    public long Low { get; }

    /// <summary>The larger id.</summary>
    public long High { get; }

    /// <summary>True when <paramref name="id"/> is one of the two.</summary>
    public bool Contains(long id) => id == Low || id == High;

    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Low} <-> {High}");
}

/// <summary>A pair the tool could not change, and why.</summary>
/// <param name="A">One element id.</param>
/// <param name="B">The other element id.</param>
/// <param name="Reason">Revit's message, or the tool's own.</param>
public sealed record PairFailure(long A, long B, string Reason)
{
    /// <summary>The line shown in a result report: "123 &lt;-&gt; 456   (reason)".</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{A} <-> {B}   ({Reason})");
}
