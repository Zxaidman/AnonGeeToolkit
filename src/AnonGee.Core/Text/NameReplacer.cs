namespace AnonGee.Core.Text;

/// <summary>
/// Find-and-replace on element names, the rule behind every Bulk Rename tool.
/// </summary>
/// <remarks>
/// Replaces every occurrence, left to right, without regular expressions, so a
/// user typing <c>(</c> or <c>*</c> gets a literal match. Ported from
/// <c>anongee_bulktools/bulk_rename.py</c> (<c>_replace_cs</c> / <c>_replace_ci</c>).
/// </remarks>
public static class NameReplacer
{
    /// <summary>Replaces every occurrence of <paramref name="find"/> in <paramref name="text"/>.</summary>
    /// <param name="text">The current name.</param>
    /// <param name="find">Text to look for. Empty means "no change".</param>
    /// <param name="replacement">Text to put in its place. May be empty (deletes the match).</param>
    /// <param name="matchCase">True for an ordinal, case-sensitive match.</param>
    /// <returns>The new name, and whether anything matched.</returns>
    public static (string Result, bool Changed) Replace(string text, string find, string replacement, bool matchCase)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(replacement);

        if (string.IsNullOrEmpty(find))
        {
            return (text, false);
        }

        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (text.IndexOf(find, comparison) < 0)
        {
            return (text, false);
        }

        // string.Replace(string, string, StringComparison) replaces all matches and
        // keeps the original casing of everything that did not match.
        return (text.Replace(find, replacement, comparison), true);
    }

    /// <summary>True when <paramref name="text"/> contains <paramref name="find"/>.</summary>
    public static bool Matches(string text, string find, bool matchCase)
    {
        ArgumentNullException.ThrowIfNull(text);
        return !string.IsNullOrEmpty(find)
            && text.Contains(find, matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
    }
}
