using AnonGee.Core.Diagnostics;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>
/// Creates, moves and names levels. Nothing here opens a transaction; creating and changing
/// need the caller's.
/// </summary>
/// <remarks>
/// Ported from <c>commands/levels.py</c> (<c>_apply</c>, <c>_name</c>, <c>_story</c>) and the
/// level helpers of BIM Generation and FramewinToBIM. A level is never deleted and never renamed
/// unless the caller asked for exactly that.
/// </remarks>
public static class LevelBuilder
{
    /// <summary>The model's levels as the datum planner sees them (name, id, elevation mm).</summary>
    public static IReadOnlyList<ExistingLevel> Existing(Document document) =>
        ModelDatum.Levels(document).Select(l => new ExistingLevel(l.Name, l.Id.Value, l.ElevationMm)).ToList();

    /// <summary>Folded name to level: how a workbook reaches a level (exact but for case and spacing).</summary>
    public static IReadOnlyDictionary<string, Level> ByFoldedName(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new Dictionary<string, Level>(StringComparer.Ordinal);
        foreach (var level in new FilteredElementCollector(document).OfClass(typeof(Level)).Cast<Level>())
        {
            found[ScheduleText.Fold(level.Name)] = level;
        }

        return found;
    }

    /// <summary>The level within <paramref name="toleranceMm"/> of <paramref name="elevationMm"/>, or null.</summary>
    public static Level? At(IEnumerable<Level> levels, double elevationMm, double toleranceMm = 1.0)
    {
        ArgumentNullException.ThrowIfNull(levels);
        return levels.FirstOrDefault(l => Math.Abs(Length.FeetToMm(l.Elevation) - elevationMm) < toleranceMm);
    }

    /// <summary>
    /// Creates a level at <paramref name="elevationMm"/> and names it. A name Revit refuses (taken
    /// already, or illegal) leaves Revit's own name and a note saying so. Requires a transaction.
    /// </summary>
    public static (Level Level, string? Note) Create(Document document, double elevationMm, string? name)
    {
        ArgumentNullException.ThrowIfNull(document);
        var level = Level.Create(document, Length.MmToFeet(elevationMm));
        var note = string.IsNullOrEmpty(name) ? null : Rename(level, name);
        return (level, note is null ? null : $"created at {ScheduleText.G(elevationMm)} mm but {note}");
    }

    /// <summary>Names a level. Null when it took, else why not ("Revit would not take the name ...").</summary>
    public static string? Rename(Level level, string name)
    {
        ArgumentNullException.ThrowIfNull(level);
        if (level.Name == name)
        {
            return null;
        }

        try
        {
            level.Name = name;
            return null;
        }
        catch (Exception ex) when (ex is RevitException or ArgumentException or InvalidOperationException)
        {
            FileLog.Info($"Level '{level.Name}': name '{name}' refused: {ex.Message}");
            return $"Revit would not take the name '{name}': {ex.Message}";
        }
    }

    /// <summary>Moves a level to <paramref name="elevationMm"/>. Requires a transaction.</summary>
    public static void Move(Level level, double elevationMm)
    {
        ArgumentNullException.ThrowIfNull(level);
        level.Elevation = Length.MmToFeet(elevationMm);
    }

    /// <summary>
    /// Sets the Building Story flag, only when the sheet said something: null means the sheet was
    /// silent, and what it did not say is not changed. Never throws.
    /// </summary>
    public static bool SetStory(Level level, bool? story)
    {
        ArgumentNullException.ThrowIfNull(level);
        if (story is not { } value || level.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY) is not { IsReadOnly: false } parameter)
        {
            return false;
        }

        try
        {
            return parameter.Set(value ? 1 : 0);
        }
        catch (RevitException ex)
        {
            FileLog.Info($"Level '{level.Name}': story flag not set: {ex.Message}");
            return false;
        }
    }
}
