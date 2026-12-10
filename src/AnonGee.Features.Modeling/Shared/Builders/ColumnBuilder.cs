using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>
/// Places structural columns between two levels, and reads back the ones already there.
/// Nothing here opens a transaction.
/// </summary>
/// <remarks>
/// Ported from <c>structural/columns.py</c> and the column placement of BIM Generation and
/// FramewinToBIM. The point is where the column stands; its height comes from the two levels,
/// never from the point. A column with no top level is left at the family's height and the
/// caller says so: silently making one up is how a model fills with columns that stop halfway.
/// </remarks>
public static class ColumnBuilder
{
    /// <summary>Places one column. Requires a transaction.</summary>
    public static FamilyInstance Create(
        Document document, Point2 pointMm, FamilySymbol symbol, Level baseLevel, Level? topLevel = null, double? baseOffsetMm = 0.0, double? topOffsetMm = 0.0)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(symbol);
        ArgumentNullException.ThrowIfNull(baseLevel);
        TypeMaker.Activate(document, symbol);
        var point = new XYZ(Length.MmToFeet(pointMm.X), Length.MmToFeet(pointMm.Y), baseLevel.Elevation);
        var instance = document.Create.NewFamilyInstance(point, symbol, baseLevel, StructuralType.Column);
        SetLevels(instance, topLevel, baseOffsetMm, topOffsetMm);
        return instance;
    }

    /// <summary>Sets the top level (when given) and both offsets. Never throws.</summary>
    public static void SetLevels(Element instance, Level? topLevel, double? baseOffsetMm = 0.0, double? topOffsetMm = 0.0)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (topLevel is not null)
        {
            Parameters.Set(instance, BuiltInParameter.FAMILY_TOP_LEVEL_PARAM, topLevel.Id);
        }

        Parameters.Set(instance, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM, Length.MmToFeet(baseOffsetMm ?? 0.0));
        Parameters.Set(instance, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM, Length.MmToFeet(topOffsetMm ?? 0.0));
    }

    /// <summary>
    /// The columns already there, as the placement planner matches them: where each stands, on
    /// which base level, of which type. One with no location point is skipped, not guessed at.
    /// </summary>
    public static IReadOnlyList<ExistingPlacement> Placed(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new List<ExistingPlacement>();
        foreach (var instance in new FilteredElementCollector(document).OfCategory(BuiltInCategory.OST_StructuralColumns)
                     .OfClass(typeof(FamilyInstance)).WhereElementIsNotElementType().Cast<FamilyInstance>())
        {
            if (instance.Location is not LocationPoint location)
            {
                continue;
            }

            found.Add(new ExistingPlacement(
                instance.Id.Value,
                new Point2(Length.FeetToMm(location.Point.X), Length.FeetToMm(location.Point.Y)),
                Parameters.LevelName(document, instance, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, BuiltInParameter.SCHEDULE_BASE_LEVEL_PARAM),
                Parameters.TypeName(document, instance)));
        }

        return found;
    }

    /// <summary>Changes a placed column's (or beam's) type. True when it took.</summary>
    public static bool SetType(FamilyInstance instance, FamilySymbol symbol)
    {
        ArgumentNullException.ThrowIfNull(instance);
        try
        {
            if (instance.Symbol.Id != symbol.Id)
            {
                instance.Symbol = symbol;
            }

            return true;
        }
        catch (Exception ex) when (ex is RevitException or ArgumentException)
        {
            AnonGee.Core.Diagnostics.FileLog.Info($"Type change to '{symbol.Name}' refused: {ex.Message}");
            return false;
        }
    }

    /// <summary>Turns a column about its own vertical axis. Requires a transaction.</summary>
    public static void Rotate(Document document, Element instance, Point2 pointMm, double? degrees)
    {
        if (degrees is { } turn && turn != 0)
        {
            FootingBuilder.Rotate(document, instance, pointMm, turn);
        }
    }
}
