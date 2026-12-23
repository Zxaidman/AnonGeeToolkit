using System.Globalization;

namespace AnonGee.Core.Settings;

/// <summary>
/// The choices a tool window remembers between runs (operation, values, options), saved with
/// <see cref="ISettingsStore"/>. Plain text by name, so a tool can add or drop a choice without
/// breaking files written by an older version: a missing or unreadable value gives the default.
/// </summary>
/// <remarks>
/// Every getter takes the default the tool starts with, so reading an empty
/// <see cref="ToolChoices"/> is how a window resets itself.
/// </remarks>
public sealed class ToolChoices
{
    private const char ListSeparator = '\n';

    /// <summary>The saved values by name (public for JSON).</summary>
    public Dictionary<string, string> Values { get; set; } = new(StringComparer.Ordinal);

    /// <summary>True when nothing is saved.</summary>
    public bool IsEmpty => Values.Count == 0;

    /// <summary>Saves <paramref name="value"/> under <paramref name="name"/>, in invariant culture.</summary>
    public void Set(string name, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (value is null)
        {
            Values.Remove(name);
            return;
        }

        Values[name] = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    /// <summary>Saves <paramref name="items"/> as one value, one item per line (items must not hold line breaks).</summary>
    public void SetList(string name, IEnumerable<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        Set(name, string.Join(ListSeparator, items.Select(i => i.Replace(ListSeparator, ' '))));
    }

    /// <summary>The text saved under <paramref name="name"/>, or <paramref name="fallback"/>.</summary>
    public string Text(string name, string fallback = "") =>
        Values.TryGetValue(name, out var value) ? value : fallback;

    /// <summary>The list saved with <see cref="SetList"/>, or empty.</summary>
    public IReadOnlyList<string> List(string name) =>
        Values.TryGetValue(name, out var value) && value.Length > 0 ? value.Split(ListSeparator) : [];

    /// <summary>The number saved under <paramref name="name"/>, or <paramref name="fallback"/>.</summary>
    public double Number(string name, double fallback) =>
        Values.TryGetValue(name, out var value) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n)
            ? n
            : fallback;

    /// <summary>The whole number saved under <paramref name="name"/>, or <paramref name="fallback"/>.</summary>
    public long Whole(string name, long fallback) =>
        Values.TryGetValue(name, out var value) && long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : fallback;

    /// <summary>The yes/no saved under <paramref name="name"/>, or <paramref name="fallback"/>.</summary>
    public bool Flag(string name, bool fallback) =>
        Values.TryGetValue(name, out var value) && bool.TryParse(value, out var b) ? b : fallback;

    /// <summary>The enum value saved under <paramref name="name"/>, or <paramref name="fallback"/> when missing or no longer defined.</summary>
    public T Choice<T>(string name, T fallback)
        where T : struct, Enum =>
        Values.TryGetValue(name, out var value) && Enum.TryParse<T>(value, ignoreCase: false, out var e) && Enum.IsDefined(e) ? e : fallback;
}
