using System.Globalization;
using AnonGee.Core.Text;

namespace AnonGee.Core.Links;

/// <summary>One link an action left alone, and why.</summary>
/// <param name="Name">The link's name.</param>
/// <param name="Reason">Short reason, for example "not found" or "already pinned".</param>
public sealed record LinkSkip(string Name, string Reason);

/// <summary>What one Link Manager action did across the ticked links.</summary>
/// <param name="Done">Links changed.</param>
/// <param name="Skipped">Links left alone, with the reason for each.</param>
public sealed record LinkBatchResult(int Done, IReadOnlyList<LinkSkip> Skipped)
{
    /// <summary>Nothing done, nothing skipped.</summary>
    public static LinkBatchResult Empty { get; } = new(0, []);

    /// <summary>True when every link was changed.</summary>
    public bool IsComplete => Skipped.Count == 0;

    /// <summary>
    /// One line for the status badge: "Reloaded 3 links · skipped 2: Arch.rvt (not found), Site.dwg (imported, not linked)".
    /// Lists at most <paramref name="maxNames"/> skipped names, then "and N more".
    /// </summary>
    public string Describe(string verb, int maxNames = 3)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(verb);
        ArgumentOutOfRangeException.ThrowIfNegative(maxNames);
        var text = $"{verb} {Plural.Of(Done, "link")}";
        if (Skipped.Count == 0)
        {
            return text;
        }

        var names = string.Join(", ", Skipped.Take(maxNames).Select(s => $"{s.Name} ({s.Reason})"));
        var more = Skipped.Count > maxNames
            ? string.Create(CultureInfo.InvariantCulture, $" and {Skipped.Count - maxNames} more")
            : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{text} · skipped {Skipped.Count}: {names}{more}");
    }
}

/// <summary>Collects a <see cref="LinkBatchResult"/> while an action runs. Not thread-safe.</summary>
public sealed class LinkBatchBuilder
{
    private readonly List<LinkSkip> _skipped = [];
    private int _done;

    /// <summary>Counts one changed link.</summary>
    public void Done() => _done++;

    /// <summary>Records one skipped link.</summary>
    public void Skip(string name, string reason) => _skipped.Add(new LinkSkip(name, reason));

    /// <summary>The result so far.</summary>
    public LinkBatchResult Build() => new(_done, _skipped.ToList());
}
