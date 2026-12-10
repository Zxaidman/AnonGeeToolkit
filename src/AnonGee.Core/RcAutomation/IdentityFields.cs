using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;

namespace AnonGee.Core.RcAutomation;

/// <summary>
/// What goes in the project's identity parameters (ID, ID_LIC, ID_V, ITEM, LEVEL_V), worked
/// out from the schedule. Pure. Ported from <c>rc_automation/identity.py</c>.
/// </summary>
/// <remarks>
/// ID is the type mark; ID_LIC the location in context (grid intersection <c>C-1</c>, or the
/// mark's suffix); ID_V the variant (the full mark on a host, layer and direction on a bar);
/// ITEM what it is as the schedule prints it (<c>2400x2400x750</c>, <c>#12-16T@200</c>);
/// LEVEL_V the level as the model spells it. Bars also carry Host Category and Host Mark.
/// </remarks>
public static class IdentityFields
{
    /// <summary>Parameter name.</summary>
    public const string Id = "ID";

    /// <summary>Parameter name.</summary>
    public const string IdLic = "ID_LIC";

    /// <summary>Parameter name.</summary>
    public const string IdV = "ID_V";

    /// <summary>Parameter name.</summary>
    public const string Item = "ITEM";

    /// <summary>Parameter name.</summary>
    public const string LevelV = "LEVEL_V";

    /// <summary>Parameter name.</summary>
    public const string HostCategory = "Host Category";

    /// <summary>Parameter name.</summary>
    public const string HostMark = "Host Mark";

    /// <summary>What separates a type mark from the rest of an instance mark, in order.</summary>
    public static readonly IReadOnlyList<char> MarkSeparators = ['-', '_', '.', ' ', '/'];

    /// <summary>
    /// The part of an instance mark that is not its type mark: (F2-C1, F2) gives C1. A mark
    /// that does not start with its type mark is returned whole.
    /// </summary>
    public static string MarkSuffix(string? mark, string? typeMark)
    {
        var text = (mark ?? string.Empty).Trim();
        var prefix = (typeMark ?? string.Empty).Trim();
        if (prefix.Length == 0 || text.Length == 0)
        {
            return text;
        }

        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        var rest = text[prefix.Length..].TrimStart([.. MarkSeparators]);
        return rest.Length > 0 ? rest : text;
    }

    /// <summary>The grid intersection (<c>C-1</c>) when there is one, else the mark's suffix.</summary>
    public static string LocationCode(string? mark, string? typeMark = "", string? gridX = "", string? gridY = "")
    {
        var x = (gridX ?? string.Empty).Trim();
        var y = (gridY ?? string.Empty).Trim();
        if (x.Length > 0 && y.Length > 0)
        {
            return $"{x}-{y}";
        }

        if (x.Length > 0 || y.Length > 0)
        {
            return x.Length > 0 ? x : y;
        }

        return MarkSuffix(mark, typeMark);
    }

    /// <summary>
    /// A pad's size as a schedule prints it. An outline pad is measured across its own extent.
    /// </summary>
    public static string FootingItem(FootingType? footingType, IReadOnlyList<Point2>? outlineMm = null)
    {
        double? length;
        double? width;
        if (outlineMm is { Count: > 0 })
        {
            length = outlineMm.Max(p => p.X) - outlineMm.Min(p => p.X);
            width = outlineMm.Max(p => p.Y) - outlineMm.Min(p => p.Y);
        }
        else
        {
            length = footingType?.LengthMm;
            width = footingType?.WidthMm;
        }

        return $"{Dimension(length)}x{Dimension(width)}x{Dimension(footingType?.ThicknessMm)}";
    }

    /// <summary>
    /// A run of bars as the schedule prints it, with the bar type's name as the model spells it.
    /// </summary>
    public static string BarItem(double? count, string? barTypeName, double? spacingMm = null)
    {
        var name = (barTypeName ?? string.Empty).Trim();
        var text = count is not null and not 0 ? $"#{ScheduleText.G(count.Value)}-" : string.Empty;
        text += name.Length > 0 ? name : "?";
        if (spacingMm is not null and not 0)
        {
            text += $"@{ScheduleText.G(spacingMm.Value)}";
        }

        return text;
    }

    /// <summary>The five identity fields for one footing.</summary>
    public static IReadOnlyDictionary<string, string> HostValues(string? mark, string? typeMark, string? levelName = "", string? item = "", string? gridX = "", string? gridY = "") =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Id] = (typeMark ?? string.Empty).Trim(),
            [IdLic] = LocationCode(mark, typeMark, gridX, gridY),
            [IdV] = (mark ?? string.Empty).Trim(),
            [Item] = item ?? string.Empty,
            [LevelV] = levelName ?? string.Empty,
        };

    /// <summary><see cref="HostValues"/> for a workbook placement row.</summary>
    public static IReadOnlyDictionary<string, string> FromPlacement(FootingPlacement placement, FootingType? footingType, string? levelName = "", IReadOnlyList<Point2>? outlineMm = null)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return HostValues(placement.Mark, placement.TypeMark, levelName, FootingItem(footingType, outlineMm), placement.GridX, placement.GridY);
    }

    /// <summary>
    /// The identity fields for one run of bars, built from the host's own values so a bar and
    /// its pad can never disagree about level or grid.
    /// </summary>
    public static IReadOnlyDictionary<string, string> RebarValues(
        IReadOnlyDictionary<string, string>? host, string? layer, string? direction, double? spacingMm, string? barTypeName, double? count, string? hostCategory = "Structural Foundations")
    {
        host ??= new Dictionary<string, string>(StringComparer.Ordinal);
        var variant = string.Join("-", new[] { (layer ?? string.Empty).Trim(), (direction ?? string.Empty).Trim() }.Where(p => p.Length > 0));
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Id] = host.GetValueOrDefault(Id, string.Empty),
            [IdLic] = host.GetValueOrDefault(IdLic, string.Empty),
            [IdV] = variant,
            [Item] = BarItem(count, barTypeName, spacingMm),
            [LevelV] = host.GetValueOrDefault(LevelV, string.Empty),
            [HostCategory] = hostCategory ?? string.Empty,
            [HostMark] = host.GetValueOrDefault(IdV, string.Empty),
        };
    }

    private static string Dimension(double? value) => value is null ? "?" : ScheduleText.G(value.Value);
}
