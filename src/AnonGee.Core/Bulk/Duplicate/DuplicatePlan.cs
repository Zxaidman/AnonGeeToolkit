using System.Globalization;
using AnonGee.Core.Text;

namespace AnonGee.Core.Bulk.Duplicate;

/// <summary>How Bulk Duplicate copies a view or sheet.</summary>
public enum DuplicateMode
{
    /// <summary>The view only (model elements show, no annotation). Sheets: the sheet and title block only.</summary>
    Duplicate,

    /// <summary>The view with its annotation and detailing. Sheets: also the views placed on them, with detailing.</summary>
    WithDetailing,

    /// <summary>A dependent view that follows its parent. Sheets: also the views on them, as dependents.</summary>
    AsDependent,
}

/// <summary>One copy to make.</summary>
/// <param name="SourceId">The view or sheet copied.</param>
/// <param name="SourceName">Its name.</param>
/// <param name="NewName">The copy's name, unique in the model.</param>
/// <param name="CopyNumber">1 for the first copy of the source, 2 for the second...</param>
public sealed record DuplicateStep(long SourceId, string SourceName, string NewName, int CopyNumber);

/// <summary>Names every copy of a Bulk Duplicate run before anything is created, so the preview is exact.</summary>
public static class DuplicatePlan
{
    /// <summary>Token replaced by the source name.</summary>
    public const string NameToken = "{name}";

    /// <summary>Token replaced by the copy number.</summary>
    public const string NumberToken = "{n}";

    /// <summary>The naming pattern used when the user sets none: "Level 1 Copy 1".</summary>
    public const string DefaultPattern = "{name} Copy {n}";

    /// <summary>Why <paramref name="pattern"/> cannot name copies, or null.</summary>
    public static string? PatternError(string pattern) =>
        string.IsNullOrWhiteSpace(pattern) ? "Type a naming pattern."
        : !pattern.Contains(NumberToken, StringComparison.Ordinal) && !pattern.Contains(NameToken, StringComparison.Ordinal)
            ? "The pattern needs {name} or {n}, or every copy gets the same name."
            : null;

    /// <summary>
    /// Plans <paramref name="copies"/> copies of each source. When a name is taken, the copy
    /// number counts on until it is free, so "Copy 1" exists → "Copy 2".
    /// </summary>
    /// <param name="existing">Every name in the model's scope (views and sheets share one scope per kind).</param>
    /// <param name="sources">Items to copy.</param>
    /// <param name="copies">Copies per item, 1 to 50.</param>
    /// <param name="pattern">Naming pattern with {name} and {n}.</param>
    public static IReadOnlyList<DuplicateStep> Create(IEnumerable<string> existing, IEnumerable<NamedItem> sources, int copies, string pattern)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentOutOfRangeException.ThrowIfLessThan(copies, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(copies, 50);
        if (PatternError(pattern) is { } error)
        {
            throw new ArgumentException(error, nameof(pattern));
        }

        var taken = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
        var steps = new List<DuplicateStep>();
        foreach (var source in sources)
        {
            var n = 0;
            for (var copy = 1; copy <= copies; copy++)
            {
                string name;
                do
                {
                    n++;
                    name = pattern
                        .Replace(NameToken, source.Name, StringComparison.Ordinal)
                        .Replace(NumberToken, n.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                        .Trim();
                }
                while (!taken.Add(name) && n < 10_000);

                steps.Add(new DuplicateStep(source.Id, source.Name, name, copy));
            }
        }

        return steps;
    }
}
