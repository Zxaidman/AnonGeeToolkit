using System.Globalization;
using AnonGee.Core.Slabs;
using AnonGee.Core.Text;
using AnonGee.Features.Structural.Slabs;
using AnonGee.Features.Structural.Swap;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace AnonGee.Features.Structural.ConvertFloor;

/// <summary>The outcome of converting one slab.</summary>
/// <param name="OldId">The source slab's id.</param>
/// <param name="NewId">The new slab's id, when it worked.</param>
/// <param name="TargetType">The type it got.</param>
/// <param name="Delta">"area ... / vol ... / z ..." geometry comparison.</param>
/// <param name="Notes">What was copied, what was partial.</param>
internal sealed record SlabConversionResult(long OldId, ElementId? NewId, string TargetType, string Delta, IReadOnlyList<string> Notes)
{
    /// <summary>True when the slab was replaced.</summary>
    public bool Succeeded => NewId is not null;
}

/// <summary>Thrown inside a slab's transaction to roll it back with a reason.</summary>
internal sealed class SlabConversionException(string message) : Exception(message);

/// <summary>
/// Recreates one slab as its counterpart. Runs inside the caller's transaction; throws to roll
/// it back.
/// </summary>
/// <remarks>
/// Ported from Convert Slab 1.4.1 <c>convert_one</c>. Revit has no in-place category swap, so the
/// element is rebuilt: read everything, create the counterpart, replay, delete the original. The
/// element id therefore changes, which is why the window reports the losses first.
/// </remarks>
internal static class SlabConverter
{
    /// <summary>Converts the planned slab; the source is deleted on success.</summary>
    /// <exception cref="SlabConversionException">The conversion cannot complete; roll the transaction back.</exception>
    public static SlabConversionResult Convert(SlabPlanContext context)
    {
        var source = context.Floor;
        var document = source.Document;
        var plan = context.Plan;
        var notes = new List<string>();

        var before = Measure(source);
        var wasPinned = source.Pinned;
        var levelId = source.LevelId;
        var offset = source.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM)?.AsDouble() ?? 0.0;
        var structural = source.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL) is not { } flag || flag.AsInteger() != 0;
        var slopeParameter = source.get_Parameter(BuiltInParameter.ROOF_SLOPE);
        var slope = slopeParameter is { HasValue: true } ? slopeParameter.AsDouble() : 0.0;
        var openings = SlabReader.ReadOpenings(document, context.Dependents.Openings);
        var target = plan.Kind.Opposite();

        // 1. Target type. Plans are made before the run, so a type "to create" may already have
        //    been created for an earlier slab of this run: reuse it by name rather than make "X 2".
        //    (A type created by a slab whose transaction rolled back is gone again, so it is
        //    simply created anew.)
        var resolution = context.Resolution ?? throw new SlabConversionException("no target type");
        FloorType type;
        if (resolution.Kind == TypeResolutionKind.Create)
        {
            var earlier = SlabCategories.TypesOf(document, target)
                .FirstOrDefault(t => SlabTypeResolver.SameName(SlabCategories.TypeName(t), resolution.TargetName));
            if (earlier is not null)
            {
                type = earlier;
                notes.Add("reused new type");
            }
            else
            {
                type = SlabTypeFactory.Create(context.SourceType, target, resolution.TargetName);
                notes.Add($"created type '{SlabCategories.TypeName(type)}'");
            }
        }
        else
        {
            type = document.GetElement(new ElementId(resolution.TypeId!.Value)) as FloorType
                ?? throw new SlabConversionException($"type '{resolution.TargetName}' no longer exists");
        }

        // 2. Create.
        var created = SlabFactory.Create(document, context.Loops, type.Id, levelId, structural, context.SlopeArrow, slope, out var sloped);
        document.Regenerate();
        if (SlabCategories.KindOf(created) != target)
        {
            throw new SlabConversionException("created element landed in the wrong category");
        }

        // 3. Placement and parameters.
        if (created.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM) is { IsReadOnly: false } newOffset)
        {
            newOffset.Set(offset);
        }

        SlabFactory.SetStructural(created, structural);
        var (copied, missed) = ElementParameters.CopyInstance(source, created, "Convert Floor");
        notes.Add($"{copied} params copied");
        if (missed.Count > 0)
        {
            var names = missed.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            notes.Add($"{Plural.Of(names.Count, "param")} had no counterpart: {string.Join(", ", names.Take(4))}");
        }

        if (context.SlopeArrow is not null)
        {
            if (!sloped)
            {
                notes.Add("SLOPE ARROW NOT TRANSFERRED - verify");
            }

            if (created.get_Parameter(BuiltInParameter.ROOF_SLOPE) is { IsReadOnly: false } newSlope && Math.Abs(newSlope.AsDouble() - slope) > 1e-9)
            {
                newSlope.Set(slope);
            }
        }

        document.Regenerate();

        // 4. Shape edits.
        if (SlabReader.ApplyShapeEdits(created, context.Shape, context.BaseZ) is { } shapeNote)
        {
            notes.Add($"shape edits partial: {shapeNote}");
        }

        // 5. Reinforcement: re-host while the source still exists. Only Rebar has SetHostId;
        //    area and path reinforcement are lost with the source.
        var rebar = context.Dependents.Rebar;
        var rehosted = 0;
        foreach (var id in rebar)
        {
            if (document.GetElement(id) is Rebar bar)
            {
                try
                {
                    bar.SetHostId(document, created.Id);
                    rehosted++;
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    Core.Diagnostics.FileLog.Info($"Convert Floor: rebar {id.Value} not re-hosted: {ex.Message}");
                }
            }
        }

        if (rebar.Count > 0)
        {
            notes.Add($"{rehosted}/{rebar.Count} reinforcement re-hosted");
        }

        // 6. Openings.
        var made = 0;
        foreach (var curves in openings)
        {
            try
            {
                document.Create.NewOpening(created, curves, true);
                made++;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                Core.Diagnostics.FileLog.Info($"Convert Floor: opening not recreated on {created.Id.Value}: {ex.Message}");
            }
        }

        if (openings.Count > 0)
        {
            notes.Add($"{made}/{openings.Count} openings recreated");
        }

        // 7. Delete the source.
        if (wasPinned)
        {
            source.Pinned = false;
        }

        document.Delete(source.Id);
        document.Regenerate();

        // 8. Joins and pin.
        var restored = SwapReader.RestoreJoins(created, context.Joins, "Convert Floor");
        if (context.Joins.Count > 0)
        {
            notes.Add($"{restored}/{context.Joins.Count} joins restored");
        }

        if (wasPinned)
        {
            created.Pinned = true;
        }

        // 9. Verify: the regression check should read as zeros.
        document.Regenerate();
        var (delta, flagged) = GeometryDelta.Compare(before, Measure(created));
        if (flagged)
        {
            notes.Add("GEOMETRY DELTA - verify manually");
        }

        return new SlabConversionResult(plan.Id, created.Id, SlabCategories.TypeName(type), delta, notes);
    }

    private static SlabMeasure Measure(Element slab)
    {
        var box = slab.get_BoundingBox(null);
        return new SlabMeasure(
            slab.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED)?.AsDouble() ?? 0.0,
            slab.get_Parameter(BuiltInParameter.HOST_VOLUME_COMPUTED)?.AsDouble() ?? 0.0,
            box?.Min.Z,
            box?.Max.Z);
    }

    /// <summary>"12345 → 67890" for reports.</summary>
    public static string Describe(SlabConversionResult result) =>
        result.NewId is { } id
            ? string.Create(CultureInfo.InvariantCulture, $"{result.OldId} → {id.Value}")
            : string.Create(CultureInfo.InvariantCulture, $"{result.OldId}");
}
