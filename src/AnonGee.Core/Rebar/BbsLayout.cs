using AnonGee.Core.Text;

namespace AnonGee.Core.Rebar;

/// <summary>How the BBS sheet groups its rows.</summary>
public enum BbsOrganization
{
    /// <summary>One block per level, no member sub-blocks.</summary>
    PerFloor,

    /// <summary>One block per member, levels not separated.</summary>
    PerMember,

    /// <summary>Levels, then members within each level.</summary>
    Both,
}

/// <summary>A member block of the BBS sheet.</summary>
/// <param name="MemberName">Member name, or null when the sheet is not split by member.</param>
/// <param name="MemberType">Member type of the block's first bar.</param>
/// <param name="Records">The bars, in model order.</param>
public sealed record BbsMemberGroup(string? MemberName, string MemberType, IReadOnlyList<BarRecord> Records);

/// <summary>A level block of the BBS sheet.</summary>
/// <param name="FloorLevel">Level name, or null when the sheet is not split by level.</param>
/// <param name="Members">Member blocks, sorted by name.</param>
public sealed record BbsLevelGroup(string? FloorLevel, IReadOnlyList<BbsMemberGroup> Members);

/// <summary>Totals for one bar diameter.</summary>
/// <param name="DiameterMm">Diameter, mm.</param>
/// <param name="NumberOfBars">Bars of this diameter.</param>
/// <param name="TotalLengthM">Total length, m.</param>
/// <param name="TotalWeightKg">Total weight, kg.</param>
public sealed record DiameterTotal(int DiameterMm, long NumberOfBars, double TotalLengthM, double TotalWeightKg)
{
    /// <summary>"T12".</summary>
    public string Label => BarRecord.DiameterLabelOf(DiameterMm);
}

/// <summary>One row of the summary sheet's weight table: a member's weight per diameter.</summary>
/// <param name="FloorLevel">Level.</param>
/// <param name="MemberType">Member type.</param>
/// <param name="MemberName">Member.</param>
/// <param name="WeightByDiameter">kg per diameter (only diameters the member has).</param>
public sealed record MemberWeightRow(string FloorLevel, string MemberType, string MemberName, IReadOnlyDictionary<int, double> WeightByDiameter)
{
    /// <summary>Row total, kg.</summary>
    public double TotalKg => WeightByDiameter.Values.Sum();
}

/// <summary>Grouping and totals for the BBS workbook and the preview.</summary>
/// <remarks>
/// Ported from <c>output/excel_writer.py</c>. Levels and members sort naturally ("Level 2" before
/// "Level 10"); bars inside a member keep model order.
/// </remarks>
public static class BbsLayout
{
    /// <summary>Groups <paramref name="records"/> into level and member blocks for <paramref name="organization"/>.</summary>
    public static IReadOnlyList<BbsLevelGroup> Group(IEnumerable<BarRecord> records, BbsOrganization organization)
    {
        ArgumentNullException.ThrowIfNull(records);
        var list = records.ToList();
        var byLevel = organization == BbsOrganization.PerMember
            ? new List<LevelBucket> { new(null, list) }
            : list.GroupBy(r => r.FloorLevel, StringComparer.Ordinal)
                .OrderBy(g => g.Key, NaturalComparer.Instance)
                .Select(g => new LevelBucket(g.Key, g.ToList()))
                .ToList();

        return byLevel.Select(level => new BbsLevelGroup(level.Key, organization == BbsOrganization.PerFloor
                ? [new BbsMemberGroup(null, level.Records.Count > 0 ? level.Records[0].MemberType : string.Empty, level.Records)]
                : level.Records.GroupBy(r => r.MemberName, StringComparer.Ordinal)
                    .OrderBy(g => g.Key, NaturalComparer.Instance)
                    .Select(g => new BbsMemberGroup(g.Key, g.First().MemberType, g.ToList()))
                    .ToList()))
            .ToList();
    }

    /// <summary>Totals per diameter, smallest first.</summary>
    public static IReadOnlyList<DiameterTotal> ByDiameter(IEnumerable<BarRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return records.GroupBy(r => r.DiameterMm)
            .OrderBy(g => g.Key)
            .Select(g => new DiameterTotal(g.Key, g.Sum(r => (long)r.NumberOfBars), g.Sum(r => r.TotalLengthM), g.Sum(r => r.TotalWeightKg)))
            .ToList();
    }

    /// <summary>Every diameter in the schedule, smallest first.</summary>
    public static IReadOnlyList<int> Diameters(IEnumerable<BarRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return records.Select(r => r.DiameterMm).Distinct().Order().ToList();
    }

    /// <summary>The summary sheet's weight table, by level then "type:member".</summary>
    public static IReadOnlyList<IGrouping<string, MemberWeightRow>> WeightByLevelAndMember(IEnumerable<BarRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return records
            .GroupBy(r => (r.FloorLevel, r.MemberType, r.MemberName))
            .Select(g => new MemberWeightRow(g.Key.FloorLevel, g.Key.MemberType, g.Key.MemberName,
                g.GroupBy(r => r.DiameterMm).ToDictionary(d => d.Key, d => d.Sum(r => r.TotalWeightKg))))
            .OrderBy(row => row.MemberType + ":" + row.MemberName, NaturalComparer.Instance)
            .GroupBy(row => row.FloorLevel, StringComparer.Ordinal)
            .OrderBy(g => g.Key, NaturalComparer.Instance)
            .ToList();
    }

    /// <summary>The default export name: "&lt;project&gt;_BBS_&lt;standard&gt;_&lt;yyyyMMdd&gt;" ("Project" when blank).</summary>
    public static string DefaultFileName(string? projectName, RebarStandard standard, DateTime date)
    {
        ArgumentNullException.ThrowIfNull(standard);
        var project = string.IsNullOrWhiteSpace(projectName) ? "Project" : projectName.Trim();
        return $"{project}_BBS_{standard.ShortName}_{date.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture)}";
    }

    private sealed record LevelBucket(string? Key, List<BarRecord> Records);
}
