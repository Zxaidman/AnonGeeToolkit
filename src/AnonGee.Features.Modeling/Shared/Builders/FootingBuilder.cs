using AnonGee.Core.Geometry2D;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>A floor type offered as a footing type.</summary>
/// <param name="Name">The type's name.</param>
/// <param name="Id">Its element id.</param>
/// <param name="IsFoundation">True when it is in the Structural Foundations category.</param>
public sealed record FloorTypeChoice(string Name, ElementId Id, bool IsFoundation);

/// <summary>
/// Creates foundation pads as floors (sketched outlines), and the floor types they use.
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/footings.py</c>. A floor is a sketched outline, so a pad that
/// is not rectangular (a combined footing, a cut corner) is just a different list of points.</para>
/// <para><b>Every pad is flagged structural:</b> a floor that is not looks identical in every
/// view and refuses every bar.</para>
/// <para><b>A type per thickness:</b> setting the thickness on a shared type would silently
/// resize every footing already using it, so a type is duplicated per thickness, once.</para>
/// <para>Nothing here opens a transaction; the caller's run owns them.</para>
/// </remarks>
public static class FootingBuilder
{
    /// <summary>The name a per-thickness type gets, "{0}" being the whole millimetres.</summary>
    public const string TypeNameFormat = "RC Footing {0} mm";

    /// <summary>The per-thickness type name, for example "RC Footing 900 mm".</summary>
    public static string TypeName(long thicknessMm) => $"RC Footing {thicknessMm.ToString(System.Globalization.CultureInfo.InvariantCulture)} mm";

    /// <summary>An outline edge shorter than this (feet, about 0.8 mm) is dropped.</summary>
    public const double MinEdgeFeet = 0.0026;

    /// <summary>
    /// Floor types worth offering: Structural Foundation types first, then the rest (a project
    /// without a foundation type can still place pads, filed under Floors), each sorted by name.
    /// </summary>
    public static IReadOnlyList<FloorTypeChoice> FoundationTypes(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var foundationId = (long)BuiltInCategory.OST_StructuralFoundation;
        return new FilteredElementCollector(document).OfClass(typeof(FloorType)).Cast<FloorType>()
            .Select(t => new FloorTypeChoice(t.Name, t.Id, t.Category?.Id.Value == foundationId))
            .OrderByDescending(c => c.IsFoundation)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The type a run should start from (the first foundation type, else any floor type), or null.</summary>
    public static ElementId? DefaultTypeId(Document document) => FoundationTypes(document) is { Count: > 0 } types ? types[0].Id : null;

    /// <summary>A floor type's total thickness in mm, or null.</summary>
    public static double? ThicknessMm(FloorType floorType)
    {
        ArgumentNullException.ThrowIfNull(floorType);
        if (floorType.get_Parameter(BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM) is { HasValue: true } parameter)
        {
            return Length.FeetToMm(parameter.AsDouble());
        }

        return floorType.GetCompoundStructure() is { } structure ? Length.FeetToMm(structure.GetWidth()) : null;
    }

    /// <summary>Sets a type's thickness through its first core layer. True when it took.</summary>
    public static bool SetThickness(FloorType floorType, double valueMm)
    {
        ArgumentNullException.ThrowIfNull(floorType);
        try
        {
            var structure = floorType.GetCompoundStructure();
            if (structure is null)
            {
                return false;
            }

            structure.SetLayerWidth(structure.GetFirstCoreLayerIndex(), Length.MmToFeet(valueMm));
            floorType.SetCompoundStructure(structure);
            return true;
        }
        catch (RevitException ex)
        {
            FileLog.Info($"Footing type '{floorType.Name}': thickness not set: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// The house-named floor type, found or duplicated. The NAMING sheet's
    /// <paramref name="houseName"/> is the identity (see <see cref="TypeNaming.Choose"/>);
    /// <paramref name="wanted"/> is the workbook's own name. Duplicated from the default type,
    /// never authored, so it keeps the template's concrete. Requires a transaction when it duplicates.
    /// </summary>
    public static (FloorType? Type, string Note) EnsureNamedType(Document document, string wanted, double? thicknessMm, IDictionary<string, FloorType> cache, string? houseName = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(cache);
        var key = ScheduleText.Fold(string.IsNullOrEmpty(houseName) ? wanted : houseName);
        if (cache.TryGetValue(key, out var cached))
        {
            return (cached, string.Empty);
        }

        var types = new FilteredElementCollector(document).OfClass(typeof(FloorType)).Cast<FloorType>().ToList();
        var loaded = types.Select(t => new LoadedType(t.Name, t.Name, string.Empty, t.Id.Value)).ToList();
        var (index, note) = TypeNaming.Choose(loaded, houseName, wanted);
        if (index is { } i)
        {
            cache[key] = types[i];
            return (types[i], note);
        }

        if (DefaultTypeId(document) is not { } baseId || document.GetElement(baseId) is not FloorType baseType)
        {
            return (null, "this model has no floor or foundation type at all, so there is nothing to duplicate a pad type from");
        }

        var name = TypeNaming.Sanitise(string.IsNullOrEmpty(houseName) ? wanted : houseName);
        if (name.Length == 0)
        {
            name = wanted;
        }

        FloorType duplicated;
        try
        {
            duplicated = (FloorType)baseType.Duplicate(name);
        }
        catch (RevitException ex)
        {
            cache[key] = baseType;
            return (baseType, $"could not create a type called '{name}' ({ex.GetType().Name}: {ex.Message}); using '{baseType.Name}' as it is, so its thickness is that type's and not the sheet's");
        }

        cache[key] = duplicated;
        if (thicknessMm is not { } thick || thick == 0)
        {
            return (duplicated, $"created '{name}' from '{baseType.Name}'");
        }

        return SetThickness(duplicated, thick)
            ? (duplicated, $"created '{name}' at {ScheduleText.G(thick)} thick")
            : (duplicated, $"created '{name}' but could not set its thickness to {ScheduleText.G(thick)} - check the type's structure");
    }

    /// <summary>
    /// A floor type of this thickness, duplicated from <paramref name="baseTypeId"/> once and
    /// named <see cref="TypeNameFormat"/>. Reuses the base when it already measures right, and a
    /// type already named for the thickness, so a second run adds nothing. Requires a transaction
    /// when it duplicates.
    /// </summary>
    public static (FloorType? Type, string? Note) ResolveType(Document document, ElementId baseTypeId, double? valueMm, IDictionary<long, FloorType> cache)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(cache);
        if (document.GetElement(baseTypeId) is not FloorType baseType)
        {
            return (null, "the base floor type could not be resolved");
        }

        if (valueMm is not { } value || value == 0)
        {
            return (baseType, null);
        }

        var key = (long)Math.Round(value, MidpointRounding.ToEven);
        if (cache.TryGetValue(key, out var cached))
        {
            return (cached, null);
        }

        if (ThicknessMm(baseType) is { } existing && Math.Abs(existing - value) < 0.5)
        {
            cache[key] = baseType;
            return (baseType, null);
        }

        var wanted = TypeName(key);
        if (new FilteredElementCollector(document).OfClass(typeof(FloorType)).Cast<FloorType>().FirstOrDefault(t => t.Name == wanted) is { } named)
        {
            cache[key] = named;
            return (named, null);
        }

        FloorType duplicated;
        try
        {
            duplicated = (FloorType)baseType.Duplicate(wanted);
        }
        catch (RevitException ex)
        {
            cache[key] = baseType;
            return (baseType, $"could not create a {key} mm type ({ex.Message}); using '{baseType.Name}' as it is");
        }

        if (!SetThickness(duplicated, value))
        {
            return (duplicated, $"created '{wanted}' but could not set its thickness — check the type's structure");
        }

        cache[key] = duplicated;
        return (duplicated, null);
    }

    /// <summary>
    /// A closed loop from local millimetre points: rotated about the pad's own origin, then
    /// offset to <paramref name="originMm"/>. Edges shorter than <see cref="MinEdgeFeet"/> are
    /// dropped and counted.
    /// </summary>
    public static (CurveLoop Loop, int Skipped) CurveLoopFrom(IReadOnlyList<Point2> pointsMm, Point2 originMm = default, double rotationDegrees = 0.0)
    {
        ArgumentNullException.ThrowIfNull(pointsMm);
        var placed = pointsMm.Select(p =>
        {
            var turned = GridGeometry.Rotate(p, rotationDegrees);
            return new XYZ(Length.MmToFeet(turned.X + originMm.X), Length.MmToFeet(turned.Y + originMm.Y), 0.0);
        }).ToList();
        var loop = new CurveLoop();
        var skipped = 0;
        for (var i = 0; i < placed.Count; i++)
        {
            var start = placed[i];
            var end = placed[(i + 1) % placed.Count];
            if (start.DistanceTo(end) < MinEdgeFeet)
            {
                skipped++;
                continue;
            }

            loop.Append(Line.CreateBound(start, end));
        }

        return (loop, skipped);
    }

    /// <summary>Flags a floor structural. Without it Revit accepts no reinforcement.</summary>
    public static bool SetStructural(Element floor)
    {
        ArgumentNullException.ThrowIfNull(floor);
        var parameter = floor.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL);
        return parameter is { IsReadOnly: false } && parameter.Set(1);
    }

    /// <summary>Writes the instance Mark, when there is one to write.</summary>
    public static bool SetMark(Element element, string? mark)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (string.IsNullOrEmpty(mark))
        {
            return false;
        }

        var parameter = element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
        return parameter is { IsReadOnly: false } && parameter.Set(mark);
    }

    /// <summary>
    /// Puts the pad's top at its level plus the scheduled offset. A foundation family hangs below
    /// its level; a floor sits with its top there, so the offset is stated, never assumed.
    /// </summary>
    public static bool SitOnLevel(Element floor, double? offsetMm)
    {
        ArgumentNullException.ThrowIfNull(floor);
        foreach (var builtIn in new[] { BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM, BuiltInParameter.STRUCTURAL_ELEVATION_AT_BOTTOM })
        {
            if (floor.get_Parameter(builtIn) is not { IsReadOnly: false } parameter)
            {
                continue;
            }

            try
            {
                if (parameter.Set(Length.MmToFeet(offsetMm ?? 0.0)))
                {
                    return true;
                }
            }
            catch (RevitException ex)
            {
                FileLog.Info($"Footing: {builtIn} refused the offset: {ex.Message}");
            }
        }

        return false;
    }

    /// <summary>
    /// Places one pad: outline, structural flag, top at level plus offset, Mark. Requires a
    /// transaction. Throws when the pad cannot be made (the caller reports it as a row).
    /// </summary>
    public static (Floor Floor, int SkippedEdges) Create(
        Document document, IReadOnlyList<Point2> pointsMm, ElementId floorTypeId, ElementId levelId,
        Point2 originMm = default, double rotationDegrees = 0.0, double? offsetMm = 0.0, string? mark = "")
    {
        ArgumentNullException.ThrowIfNull(document);
        var (loop, skipped) = CurveLoopFrom(pointsMm, originMm, rotationDegrees);
        if (loop.NumberOfCurves() < 3)
        {
            throw new InvalidOperationException("the outline has fewer than three usable edges");
        }

        var floor = Floor.Create(document, [loop], floorTypeId, levelId);
        SetStructural(floor);
        document.Regenerate();
        SitOnLevel(floor, offsetMm);
        SetMark(floor, mark);
        return (floor, skipped);
    }

    /// <summary>Turns a placed element about a vertical axis through <paramref name="pointMm"/>. Requires a transaction.</summary>
    public static bool Rotate(Document document, Element element, Point2 pointMm, double rotationDegrees)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(element);
        if (rotationDegrees == 0)
        {
            return false;
        }

        var axis = Line.CreateUnbound(new XYZ(Length.MmToFeet(pointMm.X), Length.MmToFeet(pointMm.Y), 0.0), XYZ.BasisZ);
        ElementTransformUtils.RotateElement(document, element.Id, axis, Angle.DegreesToRadians(rotationDegrees));
        return true;
    }
}
