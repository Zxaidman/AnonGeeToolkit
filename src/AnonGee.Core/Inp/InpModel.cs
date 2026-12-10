using AnonGee.Core.Structural;

namespace AnonGee.Core.Inp;

/// <summary>A column block: name, height and its four plan corners (metres) at its base.</summary>
/// <param name="Name">The name the file gives it (for example C12).</param>
/// <param name="BottomM">Base elevation (the corners' Z), metres.</param>
/// <param name="TopM">Base plus the absolute height the block gives.</param>
/// <param name="Points">The four corners, metres.</param>
public sealed record InpColumn(string Name, double BottomM, double TopM, IReadOnlyList<Point3> Points);

/// <summary>A beam block: name, top elevation and its four corners (metres) at its soffit.</summary>
/// <param name="Name">The file's name.</param>
/// <param name="TopM">Top-of-beam elevation, metres.</param>
/// <param name="Points">The four corners of its footprint, metres, at the soffit.</param>
public sealed record InpBeam(string Name, double TopM, IReadOnlyList<Point3> Points);

/// <summary>A slab block: name, top elevation, and its four corners (metres) at its bottom face.</summary>
/// <param name="Name">The file's name.</param>
/// <param name="TopM">Top-face elevation, metres (the level the slab sits on).</param>
/// <param name="BottomM">Bottom-face elevation (the lowest corner Z), metres.</param>
/// <param name="Points">The four corners, metres.</param>
public sealed record InpSlab(string Name, double TopM, double BottomM, IReadOnlyList<Point3> Points);

/// <summary>Everything a PLANWIN / FRAMEWIN .inp file describes that this tool builds.</summary>
/// <param name="Columns">Column blocks.</param>
/// <param name="Beams">Beam blocks.</param>
/// <param name="Slabs">Slab blocks.</param>
public sealed record InpModel(IReadOnlyList<InpColumn> Columns, IReadOnlyList<InpBeam> Beams, IReadOnlyList<InpSlab> Slabs)
{
    /// <summary>True when the file described nothing buildable.</summary>
    public bool IsEmpty => Columns.Count == 0 && Beams.Count == 0 && Slabs.Count == 0;

    /// <summary>
    /// Every elevation that needs a level, metres, sorted: column bases and tops, beam tops and
    /// slab tops (the slab's level is its top face).
    /// </summary>
    public IReadOnlyList<double> Elevations() =>
        Columns.SelectMany(c => new[] { c.BottomM, c.TopM })
            .Concat(Beams.Select(b => b.TopM))
            .Concat(Slabs.Select(s => s.TopM))
            .Distinct()
            .Order()
            .ToList();
}
