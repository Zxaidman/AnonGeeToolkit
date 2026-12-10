using System.Text;

namespace AnonGee.Core.Structural;

/// <summary>A loaded family type as the type rules see it.</summary>
/// <param name="Label">"Family : Type", for messages.</param>
/// <param name="Name">The type's name.</param>
/// <param name="TypeMark">Its Type Mark, or "".</param>
/// <param name="Id">The element id, opaque here.</param>
public sealed record LoadedType(string Label, string Name, string TypeMark, long Id);

/// <summary>A name to try when duplicating a type, and why it is not the first choice.</summary>
/// <param name="Name">The name.</param>
/// <param name="Reason">"preferred", or why this one is being tried instead.</param>
public sealed record TypeNameCandidate(string Name, string Reason);

/// <summary>
/// The pure half of making a family type: which loaded type a schedule means, and which
/// names to try when one has to be created. The Revit half is the Modeling builders'
/// <c>TypeMaker</c>.
/// </summary>
public static class TypeNaming
{
    /// <summary>
    /// Characters Revit refuses in an element name. Passing one to <c>Duplicate</c> throws.
    /// </summary>
    public const string Forbidden = "\\:{}[]|;<>?`~";

    /// <summary>
    /// Numbered variants to try before giving up: enough to get past a clash, few enough
    /// that a run does not quietly fill a family with "CH-230 X 600 (7)".
    /// </summary>
    public const int Variants = 3;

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
    /// Which loaded type to use, by index into <paramref name="loaded"/>, with a note when the
    /// match was anything but exact; null when none fits.
    /// </summary>
    /// <remarks>
    /// The house name (from the NAMING sheet) is the identity: a beam is "CH-230 X 600",
    /// not whatever the template calls a 230 x 600 section. With a house name only an exact
    /// name or Type Mark match counts; a type of the right size under another name is not
    /// this type. Without one, the workbook's type mark is matched on Type Mark, then name,
    /// then containment, and the loose match is reported.
    /// </remarks>
    public static (int? Index, string Note) Choose(IReadOnlyList<LoadedType> loaded, string? house, string? wanted)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        var houseKey = ScheduleText.Fold(house);
        var wantedKey = ScheduleText.Fold(wanted);
        if (houseKey.Length > 0)
        {
            for (var i = 0; i < loaded.Count; i++)
            {
                if (ScheduleText.Fold(loaded[i].Name) == houseKey)
                {
                    return (i, string.Empty);
                }
            }

            for (var i = 0; i < loaded.Count; i++)
            {
                if (loaded[i].TypeMark.Length > 0 && ScheduleText.Fold(loaded[i].TypeMark) == houseKey)
                {
                    return (i, $"matched '{house}' on its Type Mark, in {loaded[i].Label}");
                }
            }

            return (null, string.Empty);
        }

        if (wantedKey.Length == 0)
        {
            return (null, string.Empty);
        }

        for (var i = 0; i < loaded.Count; i++)
        {
            if (loaded[i].TypeMark.Length > 0 && ScheduleText.Fold(loaded[i].TypeMark) == wantedKey)
            {
                return (i, string.Empty);
            }
        }

        for (var i = 0; i < loaded.Count; i++)
        {
            if (ScheduleText.Fold(loaded[i].Name) == wantedKey)
            {
                return (i, string.Empty);
            }
        }

        for (var i = 0; i < loaded.Count; i++)
        {
            if (ScheduleText.Fold(loaded[i].Name).Contains(wantedKey, StringComparison.Ordinal))
            {
                return (i, $"matched '{wanted}' to {loaded[i].Label} - the NAMING sheet gave no name for it, so the model's own was used");
            }
        }

        return (null, string.Empty);
    }

    /// <summary>The names to try when duplicating, in order, each with why it is not the first.</summary>
    public static IReadOnlyList<TypeNameCandidate> Candidates(string? preferred, string? fallback)
    {
        var first = Sanitise(preferred);
        var second = Sanitise(fallback);
        var found = new List<TypeNameCandidate>();
        if (first.Length > 0)
        {
            found.Add(new TypeNameCandidate(first, "preferred"));
        }

        if (second.Length > 0 && ScheduleText.Fold(second) != ScheduleText.Fold(first))
        {
            found.Add(new TypeNameCandidate(second, "the naming sheet's name was refused, so the workbook's TypeMark was used instead"));
        }

        var stem = first.Length > 0 ? first : second;
        if (stem.Length > 0)
        {
            for (var index = 2; index < Variants + 2; index++)
            {
                found.Add(new TypeNameCandidate($"{stem} ({index})", "the name was already taken, so it was numbered"));
            }
        }

        return found;
    }

    /// <summary>
    /// The whole numbers in a type name, in order: "300 X 600" gives [300, 600]. Order is
    /// kept: a 300 x 600 column is not a 600 x 300 one.
    /// </summary>
    public static IReadOnlyList<long> Dimensions(string? text)
    {
        var found = new List<long>();
        var digits = new StringBuilder();
        foreach (var ch in (text ?? string.Empty) + " ")
        {
            if (char.IsAsciiDigit(ch))
            {
                digits.Append(ch);
            }
            else if (digits.Length > 0)
            {
                if (long.TryParse(digits.ToString(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value))
                {
                    found.Add(value);
                }

                digits.Clear();
            }
        }

        return found;
    }

    /// <summary>One line of an exception message, cut to fit a report cell.</summary>
    public static string Shorten(string? message)
    {
        var text = string.Join(" ", (message ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length > 240 ? text[..240] : text;
    }
}
