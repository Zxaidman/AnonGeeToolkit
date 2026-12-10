using AnonGee.Core.Diagnostics;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>
/// Places beams (structural framing) between two points on a level, and reads back the ones
/// already there. Nothing here opens a transaction.
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/framing.py</c> and the beam placement of BIM Generation and
/// FramewinToBIM. A beam is placed per span; a continuous beam is several members that join.</para>
/// <para>The line is drawn at the level's own elevation and any drop applied through the end
/// elevation parameters, not by drawing the line lower: a beam drawn low has the wrong
/// reference level in every schedule.</para>
/// </remarks>
public static class FramingBuilder
{
    /// <summary>A beam shorter than this is a mistake in the sheet, not a beam.</summary>
    public const double MinimumSpanMm = 50.0;

    /// <summary>
    /// Places one beam. <paramref name="disallowJoins"/> stops Revit's automatic end join from
    /// pushing a beam already cut back to a column face back through the column. Requires a
    /// transaction. Throws <see cref="System.InvalidOperationException"/> when nothing is left of it.
    /// </summary>
    public static FamilyInstance Create(
        Document document, Point2 startMm, Point2 endMm, FamilySymbol symbol, Level level,
        double offsetMm = 0.0, bool stateJustification = true, bool disallowJoins = true)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(symbol);
        ArgumentNullException.ThrowIfNull(level);
        var start = new XYZ(Length.MmToFeet(startMm.X), Length.MmToFeet(startMm.Y), level.Elevation);
        var end = new XYZ(Length.MmToFeet(endMm.X), Length.MmToFeet(endMm.Y), level.Elevation);
        if (start.DistanceTo(end) < Length.MmToFeet(MinimumSpanMm))
        {
            throw new InvalidOperationException("nothing is left of this beam once it is cut back to the column faces");
        }

        TypeMaker.Activate(document, symbol);
        var instance = document.Create.NewFamilyInstance(Line.CreateBound(start, end), symbol, level, StructuralType.Beam);
        if (stateJustification)
        {
            StateJustification(instance, offsetMm);
        }

        if (disallowJoins)
        {
            for (var endIndex = 0; endIndex < 2; endIndex++)
            {
                try
                {
                    StructuralFramingUtils.DisallowJoinAtEnd(instance, endIndex);
                }
                catch (RevitException ex)
                {
                    FileLog.Info($"Beam {instance.Id.Value}: join at end {endIndex} left allowed: {ex.Message}");
                }
            }
        }

        return instance;
    }

    /// <summary>
    /// Says where the beam sits in its own section rather than inheriting it.
    /// <c>NewFamilyInstance</c> gives a beam whatever the last placement left behind: one real run
    /// arrived with a z offset of -1500 carried into ninety beams. So every one is stated, and
    /// the sheet's offset drops the whole beam through the end elevations.
    /// </summary>
    public static void StateJustification(Element instance, double offsetMm)
    {
        ArgumentNullException.ThrowIfNull(instance);
        Parameters.Set(instance, BuiltInParameter.YZ_JUSTIFICATION, 0);   // Uniform
        Parameters.Set(instance, BuiltInParameter.Y_JUSTIFICATION, 2);    // Origin
        Parameters.Set(instance, BuiltInParameter.Y_OFFSET_VALUE, 0.0);
        Parameters.Set(instance, BuiltInParameter.Z_JUSTIFICATION, 0);    // Top
        Parameters.Set(instance, BuiltInParameter.Z_OFFSET_VALUE, 0.0);
        Parameters.Set(instance, BuiltInParameter.STRUCTURAL_BEAM_END0_ELEVATION, Length.MmToFeet(offsetMm));
        Parameters.Set(instance, BuiltInParameter.STRUCTURAL_BEAM_END1_ELEVATION, Length.MmToFeet(offsetMm));
    }

    /// <summary>
    /// The beams already there, keyed on their midpoint (what the planner matches: two beams
    /// sharing a midpoint on one level are the same beam).
    /// </summary>
    public static IReadOnlyList<ExistingPlacement> Placed(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new List<ExistingPlacement>();
        foreach (var instance in Instances(document))
        {
            if (instance.Location is not LocationCurve { Curve: { } curve })
            {
                continue;
            }

            var a = curve.GetEndPoint(0);
            var b = curve.GetEndPoint(1);
            found.Add(new ExistingPlacement(
                instance.Id.Value,
                new Point2(Length.FeetToMm((a.X + b.X) / 2.0), Length.FeetToMm((a.Y + b.Y) / 2.0)),
                Parameters.LevelName(document, instance, BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM, BuiltInParameter.FAMILY_LEVEL_PARAM, BuiltInParameter.SCHEDULE_LEVEL_PARAM),
                Parameters.TypeName(document, instance)));
        }

        return found;
    }

    /// <summary>Every placed framing instance.</summary>
    public static IEnumerable<FamilyInstance> Instances(Document document) =>
        new FilteredElementCollector(document).OfCategory(BuiltInCategory.OST_StructuralFraming)
            .OfClass(typeof(FamilyInstance)).WhereElementIsNotElementType().Cast<FamilyInstance>();

    /// <summary>
    /// A beam's width, feet: its type's b or Width, else the section's common width, else the
    /// narrower side of its bounding box. Null when nothing says.
    /// </summary>
    public static double? WidthFeet(FamilyInstance beam)
    {
        ArgumentNullException.ThrowIfNull(beam);
        foreach (var name in new[] { "b", "Width" })
        {
            if (beam.Symbol.LookupParameter(name) is { HasValue: true, StorageType: StorageType.Double } parameter)
            {
                return parameter.AsDouble();
            }
        }

        if (beam.Symbol.get_Parameter(BuiltInParameter.STRUCTURAL_SECTION_COMMON_WIDTH) is { HasValue: true } common)
        {
            return common.AsDouble();
        }

        return beam.get_BoundingBox(null) is { } box ? Math.Min(Math.Abs(box.Max.X - box.Min.X), Math.Abs(box.Max.Y - box.Min.Y)) : null;
    }
}
