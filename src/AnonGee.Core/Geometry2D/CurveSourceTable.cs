using System.Globalization;

namespace AnonGee.Core.Geometry2D;

/// <summary>
/// Which original curve every tessellated segment came from, so arcs survive the trip
/// through a straight-edge planar graph and can be rebuilt as real arcs afterwards.
/// </summary>
/// <remarks>
/// Index 0 is reserved for straight edges. Arcs are keyed by centre and radius rounded to
/// six decimals (feet), so the chords of one circle read from several elements share an
/// index. Ported from Draw Floor 1.4.1 <c>SourceTable</c>.
/// </remarks>
public sealed class CurveSourceTable
{
    /// <summary>The source index of every straight edge.</summary>
    public const int Line = 0;

    private readonly List<ArcSource?> _entries = [null];
    private readonly Dictionary<(double, double, double), int> _lookup = [];

    /// <summary>Number of entries, including the reserved straight entry.</summary>
    public int Count => _entries.Count;

    /// <summary>Number of distinct arcs recorded.</summary>
    public int ArcCount => _entries.Count - 1;

    /// <summary>Registers an arc and returns its index (the same index for the same circle).</summary>
    public int AddArc(double centreX, double centreY, double radius)
    {
        var key = (Math.Round(centreX, 6), Math.Round(centreY, 6), Math.Round(radius, 6));
        if (_lookup.TryGetValue(key, out var index))
        {
            return index;
        }

        index = _entries.Count;
        _entries.Add(new ArcSource(key.Item1, key.Item2, key.Item3));
        _lookup[key] = index;
        return index;
    }

    /// <summary>True when <paramref name="index"/> names an arc.</summary>
    public bool IsArc(int index) => index > Line && index < _entries.Count;

    /// <summary>The arc behind <paramref name="index"/>, or null for a straight edge.</summary>
    public ArcSource? ArcAt(int index) => IsArc(index) ? _entries[index] : null;

    /// <summary>Plain-text form of every entry, for diagnostic dumps.</summary>
    public IReadOnlyList<string> Describe() =>
        _entries.Select(e => e is null
            ? "line"
            : string.Create(CultureInfo.InvariantCulture, $"arc {e.CentreX} {e.CentreY} r{e.Radius}")).ToList();
}

/// <summary>A circle an arc segment lies on, in feet.</summary>
/// <param name="CentreX">Centre X.</param>
/// <param name="CentreY">Centre Y.</param>
/// <param name="Radius">Radius.</param>
public sealed record ArcSource(double CentreX, double CentreY, double Radius);
