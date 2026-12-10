using System.Globalization;
using System.Text;

namespace AnonGee.Core.Text;

/// <summary>Names Revit accepts for an element (views, types, levels): no forbidden characters, unique.</summary>
public static class ElementNames
{
    /// <summary>Characters Revit refuses in an element name. Setting one throws.</summary>
    public const string Forbidden = "\\:{}[]|;<>?`~";

    /// <summary>A name Revit accepts: forbidden characters become spaces, runs of spaces collapse.</summary>
    public static string Sanitise(string? name)
    {
        var builder = new StringBuilder();
        foreach (var ch in name ?? string.Empty)
        {
            builder.Append(Forbidden.Contains(ch, StringComparison.Ordinal) ? ' ' : ch);
        }

        return string.Join(" ", builder.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();
    }

    /// <summary>
    /// <paramref name="desired"/>, or "desired 2", "desired 3"... the first not in
    /// <paramref name="existing"/> (compared trimmed and case-insensitively, as Revit does).
    /// </summary>
    public static string Unique(string desired, IEnumerable<string> existing)
    {
        ArgumentNullException.ThrowIfNull(desired);
        ArgumentNullException.ThrowIfNull(existing);
        var taken = existing.Select(Normalise).ToHashSet(StringComparer.Ordinal);
        var name = desired;
        for (var n = 2; taken.Contains(Normalise(name)); n++)
        {
            name = string.Create(CultureInfo.InvariantCulture, $"{desired} {n}");
        }

        return name;
    }

    /// <summary>True when two names are the same to Revit: ignoring case and surrounding spaces.</summary>
    public static bool Same(string a, string b) => string.Equals(Normalise(a), Normalise(b), StringComparison.Ordinal);

    private static string Normalise(string name) => (name ?? string.Empty).Trim().ToUpperInvariant();
}
