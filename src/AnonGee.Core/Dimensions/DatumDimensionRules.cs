using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.Dimensions;

/// <summary>
/// Pure rules for dimensioning grids and levels as strings: which datums form one string,
/// and where along them each string sits. Shared by AutoDIM and Tag and Annotate.
/// </summary>
public static class DatumDimensionRules
{
    /// <summary>Default inset of the first string from the datum ends, in paper millimetres.</summary>
    public const double DefaultInsetPaperMm = 12.0;

    /// <summary>Default gap between the chain string and the overall string, in paper millimetres.</summary>
    public const double DefaultStringGapPaperMm = 7.0;

    /// <summary>
    /// Groups datums whose directions are parallel (either way round), keeping input order
    /// inside each group. Groups are ordered by their first member.
    /// </summary>
    /// <param name="directions">Each datum's direction in the view plane; need not be unit length.</param>
    /// <returns>Index lists into <paramref name="directions"/>; zero-length directions are left out.</returns>
    public static IReadOnlyList<IReadOnlyList<int>> GroupParallel(IReadOnlyList<Point2> directions)
    {
        ArgumentNullException.ThrowIfNull(directions);
        var groups = new List<(Point2 Axis, List<int> Members)>();
        for (var i = 0; i < directions.Count; i++)
        {
            var d = directions[i];
            var length = d.Length;
            if (length < 1e-9)
            {
                continue;
            }

            var unit = d * (1.0 / length);
            var group = groups.FindIndex(g => SelfDimensionRules.IsParallel(g.Axis.Dot(unit)));
            if (group < 0)
            {
                groups.Add((unit, [i]));
            }
            else
            {
                groups[group].Members.Add(i);
            }
        }

        return groups.Select(g => (IReadOnlyList<int>)g.Members).ToList();
    }

    /// <summary>
    /// Where along the datums each string sits, measured along the datum direction.
    /// </summary>
    /// <param name="endPositions">Every datum end along the datum direction.</param>
    /// <param name="inset">How far in from the far end the chain sits (model units).</param>
    /// <param name="bothEnds">Also place strings near the near end.</param>
    /// <returns>One position per end that gets a string: the far end first.</returns>
    public static IReadOnlyList<double> StringPositions(IEnumerable<double> endPositions, double inset, bool bothEnds)
    {
        ArgumentNullException.ThrowIfNull(endPositions);
        ArgumentOutOfRangeException.ThrowIfNegative(inset);
        var ends = endPositions.ToList();
        if (ends.Count == 0)
        {
            throw new ArgumentException("At least one datum end is needed.", nameof(endPositions));
        }

        var far = SelfDimensionRules.DatumLinePosition(ends, inset);
        if (!bothEnds)
        {
            return [far];
        }

        // Mirror the rule at the near end; datums too short for two strings get one.
        var near = -SelfDimensionRules.DatumLinePosition(ends.Select(e => -e), inset);
        return near < far - 1e-9 ? [far, near] : [far];
    }

    /// <summary>
    /// Where the overall string goes for a chain string at <paramref name="chainPosition"/>:
    /// <paramref name="gap"/> further toward that end of the datums (where the grid heads are).
    /// </summary>
    /// <param name="chainPosition">The chain string's position along the datums.</param>
    /// <param name="midpoint">The datums' midpoint along their direction; decides which way is "out".</param>
    /// <param name="gap">The gap between the two strings; not negative.</param>
    public static double OverallPosition(double chainPosition, double midpoint, double gap)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(gap);
        return chainPosition >= midpoint ? chainPosition + gap : chainPosition - gap;
    }

    /// <summary>True when an overall string adds anything: three or more datums in the chain.</summary>
    public static bool WantsOverall(int datumCount) => datumCount >= 3;
}
