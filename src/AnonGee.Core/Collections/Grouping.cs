namespace AnonGee.Core.Collections;

/// <summary>Small sequence helpers shared by tools that bucket elements.</summary>
public static class Grouping
{
    /// <summary>
    /// Groups values by a coordinate with a tolerance: values within <paramref name="tolerance"/>
    /// of the previous member join its cluster. Input order does not matter; clusters come back
    /// sorted by key. Used for "same row", "same level", "same elevation" style bucketing.
    /// </summary>
    /// <remarks>Chained clustering: a run of values each within tolerance of the next forms one cluster.</remarks>
    public static IReadOnlyList<IReadOnlyList<T>> ClusterBy<T>(IEnumerable<T> items, Func<T, double> key, double tolerance)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        if (tolerance < 0 || double.IsNaN(tolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), "Tolerance must be zero or positive.");
        }

        var clusters = new List<IReadOnlyList<T>>();
        List<T>? current = null;
        var last = double.NegativeInfinity;
        foreach (var item in items.OrderBy(key))
        {
            var value = key(item);
            if (current is null || value - last > tolerance)
            {
                current = [];
                clusters.Add(current);
            }

            current.Add(item);
            last = value;
        }

        return clusters;
    }
}
