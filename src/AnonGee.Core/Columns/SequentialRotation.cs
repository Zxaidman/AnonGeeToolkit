namespace AnonGee.Core.Columns;

/// <summary>One element's place in a sequential rotation and the angle it turns by.</summary>
/// <typeparam name="T">The element (an id in tests, a column in Revit).</typeparam>
/// <param name="Item">The element.</param>
/// <param name="AngleDegrees">Rotation about its own vertical axis, counter-clockwise.</param>
public sealed record RotationStep<T>(T Item, double AngleDegrees);

/// <summary>
/// The rules of Rotate Column: sort the columns row by row, then turn the n-th one by
/// n × (360° / count).
/// </summary>
/// <remarks>
/// Ported from <c>Action.stack/Rotate Column.pushbutton</c>. The order is by Y then X, each
/// rounded to 3 decimals (of feet) so columns on one grid line with tiny coordinate noise still
/// sort left to right. With n columns the last one turns a full 360°, which leaves it as it was:
/// that is the original tool's behaviour and is kept.
/// </remarks>
public static class SequentialRotation
{
    /// <summary>The step between consecutive columns: 360° / <paramref name="count"/>.</summary>
    public static double StepDegrees(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        return 360.0 / count;
    }

    /// <summary>
    /// Sorts <paramref name="items"/> spatially and gives each its angle.
    /// </summary>
    /// <param name="items">The columns.</param>
    /// <param name="location">Plan position (X, Y) of each; null sorts as (0, 0).</param>
    public static IReadOnlyList<RotationStep<T>> Plan<T>(IEnumerable<T> items, Func<T, (double X, double Y)?> location)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(location);
        var sorted = items
            .Select(item => (Item: item, Point: location(item) ?? (0.0, 0.0)))
            .OrderBy(p => Math.Round(p.Point.Y, 3, MidpointRounding.ToEven))
            .ThenBy(p => Math.Round(p.Point.X, 3, MidpointRounding.ToEven))
            .Select(p => p.Item)
            .ToList();
        if (sorted.Count == 0)
        {
            return [];
        }

        var step = StepDegrees(sorted.Count);
        return sorted.Select((item, index) => new RotationStep<T>(item, step * (index + 1))).ToList();
    }
}
