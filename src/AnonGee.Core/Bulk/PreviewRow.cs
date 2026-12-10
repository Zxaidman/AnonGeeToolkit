namespace AnonGee.Core.Bulk;

/// <summary>What a run will do to one item.</summary>
public enum ChangeState
{
    /// <summary>It changes.</summary>
    Change,

    /// <summary>Its value is already the target value.</summary>
    Unchanged,

    /// <summary>It is left alone; <see cref="PreviewRow.Note"/> says why.</summary>
    Skip,

    /// <summary>It would clash with another item (duplicate name or number) and is left alone.</summary>
    Conflict,
}

/// <summary>One before-and-after row of a Bulk preview.</summary>
/// <param name="Id">The element id.</param>
/// <param name="Name">What the user recognises it by.</param>
/// <param name="Before">The value now.</param>
/// <param name="After">The value after the run.</param>
/// <param name="State">Whether it changes.</param>
/// <param name="Note">Why it is skipped, or extra detail.</param>
public sealed record PreviewRow(long Id, string Name, string Before, string After, ChangeState State, string Note = "")
{
    /// <summary>Short word for the state tag: "Change", "Same", "Skip", "Conflict".</summary>
    public string StateText => State switch
    {
        ChangeState.Change => "Change",
        ChangeState.Unchanged => "Same",
        ChangeState.Skip => "Skip",
        _ => "Conflict",
    };

    /// <summary>True when the run will change this item.</summary>
    public bool WillChange => State == ChangeState.Change;
}

/// <summary>Counts of a preview, for the line above the table.</summary>
public static class PreviewSummary
{
    /// <summary>"12 to change · 2 skipped · 1 conflict" (zero counts left out).</summary>
    public static string Describe(IEnumerable<PreviewRow> rows, string verb = "change")
    {
        ArgumentNullException.ThrowIfNull(rows);
        int change = 0, skip = 0, conflict = 0;
        foreach (var row in rows)
        {
            switch (row.State)
            {
                case ChangeState.Change: change++; break;
                case ChangeState.Skip: skip++; break;
                case ChangeState.Conflict: conflict++; break;
            }
        }

        var parts = new List<string> { $"{change} to {verb}" };
        if (skip > 0)
        {
            parts.Add($"{skip} skipped");
        }

        if (conflict > 0)
        {
            parts.Add(conflict == 1 ? "1 conflict" : $"{conflict} conflicts");
        }

        return string.Join(" · ", parts);
    }
}
