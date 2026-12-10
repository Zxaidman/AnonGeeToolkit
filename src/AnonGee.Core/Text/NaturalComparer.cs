namespace AnonGee.Core.Text;

/// <summary>
/// Orders text the way people expect: "Level 2" before "Level 10", case-insensitive.
/// </summary>
/// <remarks>
/// Digit runs are compared by value (leading zeros ignored, then by length as a tie-break),
/// everything else ordinally ignoring case. Used for every list a user picks from.
/// </remarks>
public sealed class NaturalComparer : IComparer<string?>
{
    /// <summary>The shared instance.</summary>
    public static NaturalComparer Instance { get; } = new();

    /// <inheritdoc />
    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null)
        {
            return -1;
        }

        if (y is null)
        {
            return 1;
        }

        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                var startX = i;
                var startY = j;
                while (i < x.Length && char.IsDigit(x[i]))
                {
                    i++;
                }

                while (j < y.Length && char.IsDigit(y[j]))
                {
                    j++;
                }

                var numberX = x.AsSpan(startX, i - startX).TrimStart('0');
                var numberY = y.AsSpan(startY, j - startY).TrimStart('0');
                if (numberX.Length != numberY.Length)
                {
                    return numberX.Length.CompareTo(numberY.Length);
                }

                var byDigits = numberX.CompareTo(numberY, StringComparison.Ordinal);
                if (byDigits != 0)
                {
                    return byDigits;
                }

                var byLength = (i - startX).CompareTo(j - startY); // "007" after "7"
                if (byLength != 0)
                {
                    return byLength;
                }

                continue;
            }

            var byChar = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
            if (byChar != 0)
            {
                return byChar;
            }

            i++;
            j++;
        }

        return (x.Length - i).CompareTo(y.Length - j);
    }
}
