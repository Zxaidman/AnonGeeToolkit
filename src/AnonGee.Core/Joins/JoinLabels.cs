using AnonGee.Core.Text;

namespace AnonGee.Core.Joins;

/// <summary>Text the join tools show.</summary>
public static class JoinLabels
{
    /// <summary>Name shown for elements without a category.</summary>
    public const string NoCategory = "(No category)";

    /// <summary>A pick-list row for a category: "Floors (3 joins)", "Walls (1 join)".</summary>
    public static string CategoryRow(string categoryName, int joins) =>
        $"{categoryName} ({Plural.Of(joins, "join")})";
}
