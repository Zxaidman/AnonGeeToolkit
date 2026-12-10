using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;

namespace AnonGee.Core.RcAutomation;

/// <summary>Which of the three jobs the user is asking for.</summary>
public enum RcMode
{
    /// <summary>Phase 1, an empty model: create the footings and columns, then reinforce them.</summary>
    CreateAll,

    /// <summary>Phase 2, the structure is modelled: reinforce what is there.</summary>
    RebarOnly,

    /// <summary>Phase 3, structure and reinforcement both exist: compare and reconcile.</summary>
    Reconcile,
}

/// <summary>Which Revit layout rule a rebar row's numbers imply.</summary>
public enum LayoutRule
{
    /// <summary>Count only: spread across the run.</summary>
    FixedNumber,

    /// <summary>Spacing only: Revit derives the count.</summary>
    MaximumSpacing,

    /// <summary>Count and spacing: both honoured.</summary>
    NumberWithSpacing,
}

/// <summary>
/// Sheet names, modes and controlled vocabularies of the RC Automation workbook. Ported
/// from <c>rc_automation/models.py</c>. Every length is millimetres.
/// </summary>
public static class RcWorkbook
{
    /// <summary>The cover sheet: project name, units, standard.</summary>
    public const string SheetInfo = "INFO";

    /// <summary>Optional level map: schedule level name to model level name.</summary>
    public const string SheetLevels = "LEVELS";

    /// <summary>Sheet name.</summary>
    public const string SheetFootingTypes = "FOOTING_TYPES";

    /// <summary>Sheet name.</summary>
    public const string SheetFootingPlacement = "FOOTING_PLACEMENT";

    /// <summary>Sheet name.</summary>
    public const string SheetFootingRebar = "FOOTING_REBAR";

    /// <summary>Sheet name.</summary>
    public const string SheetColumnTypes = "COLUMN_TYPES";

    /// <summary>Sheet name.</summary>
    public const string SheetColumnPlacement = "COLUMN_PLACEMENT";

    /// <summary>Sheet name.</summary>
    public const string SheetColumnRebar = "COLUMN_REBAR";

    /// <summary>What else people call the INFO sheet. Matched folded.</summary>
    public static readonly IReadOnlyList<string> InfoSheetAliases = ["INFO", "PROJECT", "PROJECTINFO", "METADATA", "COVER", "SETTINGS", "README"];

    /// <summary>What else people call the LEVELS sheet. Matched folded.</summary>
    public static readonly IReadOnlyList<string> LevelsSheetAliases = ["LEVELS", "LEVELMAP", "LEVELMAPPING"];

    /// <summary>The sheets every mode reads: what a footing and a column are, and how they are reinforced.</summary>
    public static readonly IReadOnlyList<string> CoreSheets = [SheetFootingTypes, SheetFootingRebar, SheetColumnTypes, SheetColumnRebar];

    /// <summary>The sheets that say where. Required only when something is being created.</summary>
    public static readonly IReadOnlyList<string> PlacementSheets = [SheetFootingPlacement, SheetColumnPlacement];

    /// <summary>Never required.</summary>
    public static readonly IReadOnlyList<string> OptionalSheets = [SheetInfo, SheetLevels];

    /// <summary>Every sheet the parser knows how to read, whatever the mode.</summary>
    public static readonly IReadOnlyList<string> AllSheets = [.. CoreSheets, .. PlacementSheets, .. OptionalSheets];

    /// <summary>Reinforcement layer names, outermost first in each face.</summary>
    public const string LayerB1 = "B1";

    /// <summary>Second bottom layer.</summary>
    public const string LayerB2 = "B2";

    /// <summary>Outermost top layer.</summary>
    public const string LayerT1 = "T1";

    /// <summary>Second top layer.</summary>
    public const string LayerT2 = "T2";

    /// <summary>Every layer.</summary>
    public static readonly IReadOnlyList<string> Layers = [LayerB1, LayerB2, LayerT1, LayerT2];

    /// <summary>Bottom layers.</summary>
    public static readonly IReadOnlyList<string> BottomLayers = [LayerB1, LayerB2];

    /// <summary>Top layers.</summary>
    public static readonly IReadOnlyList<string> TopLayers = [LayerT1, LayerT2];

    /// <summary>Model axes a footing layer runs along.</summary>
    public static readonly IReadOnlyList<string> Directions = ["X", "Y"];

    /// <summary>A column main bar.</summary>
    public const string RoleMain = "Main";

    /// <summary>A column tie.</summary>
    public const string RoleTie = "Tie";

    /// <summary>Every bar role.</summary>
    public static readonly IReadOnlyList<string> BarRoles = [RoleMain, RoleTie];

    /// <summary>Every mode, in window order.</summary>
    public static readonly IReadOnlyList<RcMode> Modes = [RcMode.CreateAll, RcMode.RebarOnly, RcMode.Reconcile];

    /// <summary>What the window calls a mode.</summary>
    public static string Label(RcMode mode) => mode switch
    {
        RcMode.CreateAll => "Create structure and reinforcement",
        RcMode.RebarOnly => "Reinforce existing structure",
        RcMode.Reconcile => "Reconcile against the model",
        _ => mode.ToString(),
    };

    /// <summary>Which sheets <paramref name="mode"/> cannot run without.</summary>
    public static IReadOnlyList<string> RequiredSheets(RcMode mode) =>
        mode == RcMode.CreateAll ? [.. CoreSheets, .. PlacementSheets] : CoreSheets;
}

/// <summary>A row that remembers the sheet and spreadsheet row it came from.</summary>
public interface ISourcedRow
{
    /// <summary>The sheet it came from.</summary>
    string Sheet { get; }

    /// <summary>The 1-based spreadsheet row, as Excel shows it.</summary>
    int? SourceRow { get; }

    /// <summary>The type mark it belongs to.</summary>
    string TypeMark { get; }
}

/// <summary>A row of FOOTING_TYPES.</summary>
public sealed class FootingType : ISourcedRow
{
    /// <inheritdoc />
    public required string TypeMark { get; init; }

    /// <summary>Scheduled length.</summary>
    public double? LengthMm { get; init; }

    /// <summary>Scheduled width.</summary>
    public double? WidthMm { get; init; }

    /// <summary>Thickness.</summary>
    public double? ThicknessMm { get; init; }

    /// <summary>Top cover.</summary>
    public double? CoverTopMm { get; init; }

    /// <summary>Bottom cover.</summary>
    public double? CoverBottomMm { get; init; }

    /// <summary>Side cover.</summary>
    public double? CoverSideMm { get; init; }

    /// <summary>Concrete grade.</summary>
    public string Concrete { get; init; } = string.Empty;

    /// <summary>Free text.</summary>
    public string Comments { get; init; } = string.Empty;

    /// <inheritdoc />
    public string Sheet { get; init; } = RcWorkbook.SheetFootingTypes;

    /// <inheritdoc />
    public int? SourceRow { get; init; }

    /// <summary>The tightest plan or depth dimension: what cover has to fit inside.</summary>
    public double? SmallestDimensionMm() => Smallest(LengthMm, WidthMm, ThicknessMm);

    internal static double? Smallest(params double?[] values)
    {
        var known = values.Where(v => v is not null).Select(v => v!.Value).ToList();
        return known.Count > 0 ? known.Min() : null;
    }
}

/// <summary>A row of COLUMN_TYPES.</summary>
public sealed class ColumnType : ISourcedRow
{
    /// <inheritdoc />
    public required string TypeMark { get; init; }

    /// <summary>Section width.</summary>
    public double? WidthMm { get; init; }

    /// <summary>Section depth.</summary>
    public double? DepthMm { get; init; }

    /// <summary>Clear cover.</summary>
    public double? CoverMm { get; init; }

    /// <summary>Concrete grade.</summary>
    public string Concrete { get; init; } = string.Empty;

    /// <summary>Free text.</summary>
    public string Comments { get; init; } = string.Empty;

    /// <inheritdoc />
    public string Sheet { get; init; } = RcWorkbook.SheetColumnTypes;

    /// <inheritdoc />
    public int? SourceRow { get; init; }

    /// <summary>The smaller side of the section.</summary>
    public double? SmallestDimensionMm() => FootingType.Smallest(WidthMm, DepthMm);
}

/// <summary>What FOOTING_REBAR and COLUMN_REBAR rows have in common.</summary>
public abstract class RebarRow : ISourcedRow
{
    /// <inheritdoc />
    public required string TypeMark { get; init; }

    /// <summary>The Revit bar type name, if the schedule names one.</summary>
    public string BarType { get; init; } = string.Empty;

    /// <summary>Bar diameter.</summary>
    public double? DiameterMm { get; init; }

    /// <summary>Number of bars.</summary>
    public int? Count { get; init; }

    /// <summary>Centre-to-centre spacing.</summary>
    public double? SpacingMm { get; init; }

    /// <summary>Two-character BS 8666 shape code.</summary>
    public string? ShapeCode { get; init; }

    /// <summary>Free text.</summary>
    public string Comments { get; init; } = string.Empty;

    /// <inheritdoc />
    public abstract string Sheet { get; init; }

    /// <inheritdoc />
    public int? SourceRow { get; init; }

    /// <summary>
    /// Which layout rule the numbers imply: count and spacing → NumberWithSpacing, count
    /// only → FixedNumber, spacing only → MaximumSpacing, neither → null.
    /// </summary>
    public LayoutRule? LayoutRule()
    {
        var hasCount = Count is not null and not 0;
        var hasSpacing = SpacingMm is not null and not 0;
        if (hasCount && hasSpacing)
        {
            return RcAutomation.LayoutRule.NumberWithSpacing;
        }

        if (hasCount)
        {
            return RcAutomation.LayoutRule.FixedNumber;
        }

        return hasSpacing ? RcAutomation.LayoutRule.MaximumSpacing : null;
    }
}

/// <summary>One layer of reinforcement in one footing type, running one way.</summary>
public sealed class FootingRebarRow : RebarRow
{
    /// <summary>B1, B2, T1 or T2.</summary>
    public string Layer { get; init; } = string.Empty;

    /// <summary>X or Y.</summary>
    public string Direction { get; init; } = string.Empty;

    /// <summary>Cover at the bar ends, if different from the side cover.</summary>
    public double? EndCoverMm { get; init; }

    /// <inheritdoc />
    public override string Sheet { get; init; } = RcWorkbook.SheetFootingRebar;

    /// <summary>True for B1 and B2.</summary>
    public bool IsBottom => RcWorkbook.BottomLayers.Contains(Layer);

    /// <summary>True for T1 and T2.</summary>
    public bool IsTop => RcWorkbook.TopLayers.Contains(Layer);

    /// <summary>0 for the outermost layer of a face, 1 for the one behind it.</summary>
    public int? LayerIndex() => Layer switch
    {
        RcWorkbook.LayerB1 or RcWorkbook.LayerT1 => 0,
        RcWorkbook.LayerB2 or RcWorkbook.LayerT2 => 1,
        _ => null,
    };
}

/// <summary>One bar set in one column type: a main-bar group, or the ties.</summary>
public sealed class ColumnRebarRow : RebarRow
{
    /// <summary>Main or Tie.</summary>
    public string BarRole { get; init; } = string.Empty;

    /// <summary>Closer tie spacing at the column ends.</summary>
    public double? SpacingEndMm { get; init; }

    /// <summary>How far the closer spacing runs from each end.</summary>
    public double? ConfinementLengthMm { get; init; }

    /// <inheritdoc />
    public override string Sheet { get; init; } = RcWorkbook.SheetColumnRebar;

    /// <summary>True for ties.</summary>
    public bool IsTie => BarRole == RcWorkbook.RoleTie;

    /// <summary>True for main bars.</summary>
    public bool IsMain => BarRole == RcWorkbook.RoleMain;

    /// <summary>True when the row asks for closer ties at the column ends.</summary>
    public bool HasConfinement => SpacingEndMm is not null and not 0 && ConfinementLengthMm is not null and not 0;
}

/// <summary>What footing and column placements have in common: a mark, a type, a spot.</summary>
public abstract class PlacedRow : ISourcedRow
{
    /// <summary>Instance mark.</summary>
    public required string Mark { get; init; }

    /// <inheritdoc />
    public string TypeMark { get; init; } = string.Empty;

    /// <summary>Grid along X.</summary>
    public string GridX { get; init; } = string.Empty;

    /// <summary>Grid along Y.</summary>
    public string GridY { get; init; } = string.Empty;

    /// <summary>Project X, mm.</summary>
    public double? XMm { get; init; }

    /// <summary>Project Y, mm.</summary>
    public double? YMm { get; init; }

    /// <summary>Rotation, degrees.</summary>
    public double? RotationDegrees { get; init; }

    /// <inheritdoc />
    public abstract string Sheet { get; init; }

    /// <inheritdoc />
    public int? SourceRow { get; init; }

    /// <summary>Both grid names given.</summary>
    public bool HasGridReference => GridX.Length > 0 && GridY.Length > 0;

    /// <summary>Both coordinates given.</summary>
    public bool HasCoordinates => XMm is not null && YMm is not null;

    /// <summary>One way or the other.</summary>
    public bool IsLocatable => HasGridReference || HasCoordinates;

    /// <summary>How the row states its position.</summary>
    public string LocationDescription() =>
        HasGridReference ? $"{GridX}-{GridY}"
        : HasCoordinates ? $"{ScheduleText.G(XMm!.Value)}, {ScheduleText.G(YMm!.Value)}"
        : "—";
}

/// <summary>One footing instance.</summary>
public sealed class FootingPlacement : PlacedRow
{
    /// <summary>The level it sits on.</summary>
    public string Level { get; init; } = string.Empty;

    /// <summary>Top offset from the level.</summary>
    public double? TopOffsetMm { get; init; }

    /// <summary>An arbitrary outline relative to the placement point, before rotation.</summary>
    public IReadOnlyList<Point2>? Outline { get; init; }

    /// <inheritdoc />
    public override string Sheet { get; init; } = RcWorkbook.SheetFootingPlacement;

    /// <summary>True when an outline replaces the type's rectangle.</summary>
    public bool HasOutline => Outline is { Count: > 0 };
}

/// <summary>One column instance, between two levels. There is no Height.</summary>
public sealed class ColumnPlacement : PlacedRow
{
    /// <summary>Base level.</summary>
    public string BaseLevel { get; init; } = string.Empty;

    /// <summary>Base offset.</summary>
    public double? BaseOffsetMm { get; init; }

    /// <summary>Top level.</summary>
    public string TopLevel { get; init; } = string.Empty;

    /// <summary>Top offset.</summary>
    public double? TopOffsetMm { get; init; }

    /// <inheritdoc />
    public override string Sheet { get; init; } = RcWorkbook.SheetColumnPlacement;
}

/// <summary>Counts of what a workbook holds.</summary>
/// <param name="FootingTypes">Footing type rows.</param>
/// <param name="FootingRebar">Footing rebar rows.</param>
/// <param name="ColumnTypes">Column type rows.</param>
/// <param name="ColumnRebar">Column rebar rows.</param>
/// <param name="FootingPlacement">Footing placement rows.</param>
/// <param name="ColumnPlacement">Column placement rows.</param>
public sealed record WorkbookSummary(int FootingTypes, int FootingRebar, int ColumnTypes, int ColumnRebar, int FootingPlacement, int ColumnPlacement);

/// <summary>
/// Everything read out of one workbook. The lists are the source of truth and keep every
/// row, duplicates included (so the validator can see a duplicate); the by-mark lookups are
/// built beside them, first definition winning.
/// </summary>
public sealed class WorkbookData
{
    /// <summary>Creates the data, building the by-mark lookups.</summary>
    public WorkbookData(
        string? path = null,
        string? units = null,
        IEnumerable<FootingType>? footingTypes = null,
        IEnumerable<ColumnType>? columnTypes = null,
        IEnumerable<FootingRebarRow>? footingRebar = null,
        IEnumerable<ColumnRebarRow>? columnRebar = null,
        IEnumerable<FootingPlacement>? footingPlacement = null,
        IEnumerable<ColumnPlacement>? columnPlacement = null,
        IReadOnlyDictionary<string, string>? metadata = null,
        IReadOnlyList<KeyValuePair<string, string>>? levelMap = null,
        IEnumerable<string>? sheetsPresent = null)
    {
        Path = path;
        Units = units;
        FootingTypes = [.. footingTypes ?? []];
        ColumnTypes = [.. columnTypes ?? []];
        FootingRebar = [.. footingRebar ?? []];
        ColumnRebar = [.. columnRebar ?? []];
        FootingPlacements = [.. footingPlacement ?? []];
        ColumnPlacements = [.. columnPlacement ?? []];
        FootingTypeByMark = FirstByMark(FootingTypes);
        ColumnTypeByMark = FirstByMark(ColumnTypes);
        Metadata = metadata ?? new Dictionary<string, string>(StringComparer.Ordinal);
        LevelMap = levelMap ?? [];
        SheetsPresent = [.. sheetsPresent ?? []];
    }

    /// <summary>The workbook path.</summary>
    public string? Path { get; }

    /// <summary>The declared units ("mm" when accepted).</summary>
    public string? Units { get; }

    /// <summary>FOOTING_TYPES rows.</summary>
    public IReadOnlyList<FootingType> FootingTypes { get; }

    /// <summary>COLUMN_TYPES rows.</summary>
    public IReadOnlyList<ColumnType> ColumnTypes { get; }

    /// <summary>FOOTING_REBAR rows.</summary>
    public IReadOnlyList<FootingRebarRow> FootingRebar { get; }

    /// <summary>COLUMN_REBAR rows.</summary>
    public IReadOnlyList<ColumnRebarRow> ColumnRebar { get; }

    /// <summary>FOOTING_PLACEMENT rows.</summary>
    public IReadOnlyList<FootingPlacement> FootingPlacements { get; }

    /// <summary>COLUMN_PLACEMENT rows.</summary>
    public IReadOnlyList<ColumnPlacement> ColumnPlacements { get; }

    /// <summary>First footing type per mark, in sheet order.</summary>
    public IReadOnlyDictionary<string, FootingType> FootingTypeByMark { get; }

    /// <summary>First column type per mark, in sheet order.</summary>
    public IReadOnlyDictionary<string, ColumnType> ColumnTypeByMark { get; }

    /// <summary>Folded key to text, from the INFO sheet or a title block.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; }

    /// <summary>Schedule level name to model level name, from the LEVELS sheet, in sheet order.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> LevelMap { get; }

    /// <summary>Canonical names of the sheets found.</summary>
    public IReadOnlyList<string> SheetsPresent { get; }

    /// <summary>The footing type of that mark, or null.</summary>
    public FootingType? FootingType(string typeMark) => FootingTypeByMark.GetValueOrDefault(typeMark);

    /// <summary>The column type of that mark, or null.</summary>
    public ColumnType? ColumnType(string typeMark) => ColumnTypeByMark.GetValueOrDefault(typeMark);

    /// <summary>Every footing rebar row for the mark.</summary>
    public IReadOnlyList<FootingRebarRow> FootingRebarFor(string typeMark) => FootingRebar.Where(r => r.TypeMark == typeMark).ToList();

    /// <summary>Every column rebar row for the mark.</summary>
    public IReadOnlyList<ColumnRebarRow> ColumnRebarFor(string typeMark) => ColumnRebar.Where(r => r.TypeMark == typeMark).ToList();

    /// <summary>True when the workbook has nothing to act on.</summary>
    public bool IsEmpty() =>
        FootingTypes.Count == 0 && ColumnTypes.Count == 0 && FootingRebar.Count == 0
        && ColumnRebar.Count == 0 && FootingPlacements.Count == 0 && ColumnPlacements.Count == 0;

    /// <summary>Counts for the log.</summary>
    public WorkbookSummary Summary() => new(FootingTypes.Count, FootingRebar.Count, ColumnTypes.Count, ColumnRebar.Count, FootingPlacements.Count, ColumnPlacements.Count);

    private static Dictionary<string, T> FirstByMark<T>(IEnumerable<T> rows)
        where T : ISourcedRow
    {
        var lookup = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row.TypeMark.Length > 0)
            {
                lookup.TryAdd(row.TypeMark, row);
            }
        }

        return lookup;
    }
}

/// <summary>
/// The slice of BS 8666:2020 the validator needs. BBS Generator's standard module is the
/// authority for weights, radii and cutting lengths; nothing here duplicates that.
/// Ported from <c>rc_automation/standards.py</c>.
/// </summary>
public static class RcStandards
{
    /// <summary>The standard's name.</summary>
    public const string StandardName = "BS 8666:2020";

    /// <summary>BS 8666 / BS 4449 preferred sizes.</summary>
    public static readonly IReadOnlyList<int> BarDiametersMm = [6, 8, 10, 12, 16, 20, 25, 32, 40, 50];

    /// <summary>Every shape code BBS Generator can schedule.</summary>
    public static readonly IReadOnlyList<string> KnownShapeCodes = ["00", "11", "12", "13", "14", "15", "21", "31", "32", "41", "51", "60", "77"];

    /// <summary>What this tool builds geometry for. Others are reported and skipped, never substituted.</summary>
    public static readonly IReadOnlyList<string> SupportedShapeCodes = ["00", "11", "21", "51"];

    /// <summary>Closed links.</summary>
    public static readonly IReadOnlyList<string> LinkShapeCodes = ["51"];

    /// <summary>Shapes that make sense as a footing layer or column main bar.</summary>
    public static readonly IReadOnlyList<string> StraightOrBentShapeCodes = ["00", "11", "12", "13", "14", "15", "21", "31", "32", "41"];

    private static readonly Dictionary<string, string> Descriptions = new(StringComparer.Ordinal)
    {
        ["00"] = "Straight bar — no bends",
        ["11"] = "One end 90° bend (L-bar)",
        ["21"] = "U-bar / hairpin",
        ["51"] = "Closed rectangular link / stirrup",
    };

    /// <summary>True for a preferred bar size.</summary>
    public static bool IsStandardDiameter(double? diameterMm) =>
        diameterMm is not null && BarDiametersMm.Any(size => Math.Abs(diameterMm.Value - size) < 1e-9);

    /// <summary>
    /// A two-character shape code, or null. A cell holding 0 reads "00"; anything that is not
    /// a whole number from 0 to 99 is not a shape code.
    /// </summary>
    public static string? NormaliseShapeCode(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return null;
        }

        // A numeric cell arrives as invariant text: 21, 0, or 21.5.
        if (text.Length > 2 && double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number))
        {
            if (number != Math.Floor(number) || number is < 0 or > 99)
            {
                return null;
            }

            return ((int)number).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        if (text.Length > 2 || !text.All(char.IsAsciiDigit))
        {
            return null;
        }

        return text.PadLeft(2, '0');
    }

    /// <summary>A short description, falling back to the bare code.</summary>
    public static string DescribeShape(string? shapeCode) =>
        shapeCode is not null && Descriptions.TryGetValue(shapeCode, out var text) ? text : $"shape {shapeCode}";
}
