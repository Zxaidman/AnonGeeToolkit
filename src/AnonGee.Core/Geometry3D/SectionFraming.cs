namespace AnonGee.Core.Geometry3D;

/// <summary>Which way a new section looks.</summary>
public enum SectionFacing
{
    /// <summary>At the box's long side, toward model north (or east when the long side runs north-south).</summary>
    Auto,

    /// <summary>Toward model +Y.</summary>
    North,

    /// <summary>Toward model −Y.</summary>
    South,

    /// <summary>Toward model +X.</summary>
    East,

    /// <summary>Toward model −X.</summary>
    West,
}

/// <summary>Where a new section's cut plane sits in the box.</summary>
public enum SectionCut
{
    /// <summary>On the near face: everything in the box is seen, nothing is cut.</summary>
    Front,

    /// <summary>Through the middle: the box's contents are cut in half.</summary>
    Middle,
}

/// <summary>
/// The local frame and extents Revit's <c>ViewSection.CreateSection</c> takes as a
/// <c>BoundingBoxXYZ</c>: the view looks along −<see cref="BasisZ"/>, the cut plane is at
/// <c>Max.Z</c> and the far clip at <c>Min.Z</c>. X runs right and Y up on the sheet. Feet.
/// </summary>
/// <param name="Origin">Frame origin (the box centre).</param>
/// <param name="BasisX">Screen right.</param>
/// <param name="BasisY">Screen up (model Z).</param>
/// <param name="BasisZ">Toward the viewer.</param>
/// <param name="Min">Lower corner in frame coordinates.</param>
/// <param name="Max">Upper corner in frame coordinates.</param>
public readonly record struct SectionFrame(Point3 Origin, Point3 BasisX, Point3 BasisY, Point3 BasisZ, Point3 Min, Point3 Max)
{
    /// <summary>The direction the view looks (−<see cref="BasisZ"/>).</summary>
    public Point3 ViewDirection => -BasisZ;
}

/// <summary>Turns an <see cref="OrientedBox"/> into a section's frame.</summary>
/// <remarks>
/// The section always runs along one of the box's own sides, so a box turned to fit a skewed
/// wing gives a section square to that wing. A compass facing picks the box side closest to it.
/// </remarks>
public static class SectionFraming
{
    /// <summary>The frame of a section through <paramref name="box"/> looking <paramref name="facing"/>.</summary>
    public static SectionFrame For(OrientedBox box, SectionFacing facing, SectionCut cut)
    {
        var look = LookDirection(box, facing);
        var up = Point3.UnitZ;
        var toward = -look;
        var right = up.Cross(toward);

        var center = box.Center;
        double halfWidth, halfDepth;
        if (Math.Abs(look.Dot(box.AxisU)) > 0.5)
        {
            halfDepth = box.Width / 2;
            halfWidth = box.Depth / 2;
        }
        else
        {
            halfDepth = box.Depth / 2;
            halfWidth = box.Width / 2;
        }

        var halfHeight = box.Height / 2;
        var cutZ = cut == SectionCut.Middle ? 0 : halfDepth;
        return new SectionFrame(
            center,
            right,
            up,
            toward,
            new Point3(-halfWidth, -halfHeight, -halfDepth),
            new Point3(halfWidth, halfHeight, cutZ));
    }

    /// <summary>The horizontal direction the section looks: one of the box's four side normals.</summary>
    public static Point3 LookDirection(OrientedBox box, SectionFacing facing)
    {
        var u = box.AxisU;
        var v = box.AxisV;
        Point3[] candidates = [u, -u, v, -v];
        Point3 target = facing switch
        {
            SectionFacing.North => new Point3(0, 1, 0),
            SectionFacing.South => new Point3(0, -1, 0),
            SectionFacing.East => new Point3(1, 0, 0),
            SectionFacing.West => new Point3(-1, 0, 0),
            _ => AutoTarget(box),
        };

        // Prefer the candidate closest to the target; on an exact 45° tie the earlier one wins.
        var best = candidates[0];
        foreach (var c in candidates)
        {
            if (c.Dot(target) > best.Dot(target) + 1e-9)
            {
                best = c;
            }
        }

        return best;
    }

    private static Point3 AutoTarget(OrientedBox box)
    {
        // Look across the long side: along the axis of the short side.
        var across = box.Width >= box.Depth ? box.AxisV : box.AxisU;

        // Of the two senses, the one facing north; if it runs east-west exactly, the one facing east.
        var north = new Point3(0, 1, 0);
        if (Math.Abs(across.Dot(north)) > 1e-9)
        {
            return across.Dot(north) > 0 ? across : -across;
        }

        return across.X >= 0 ? across : -across;
    }
}
