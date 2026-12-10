using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Rebar;
using AnonGee.Core.Text;
using AnonGee.Core.Units;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
using AnonGee.Revit.Threading;
using AnonGee.UI.Progress;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Rebar.BbsGenerator;

/// <summary>Revit implementation of <see cref="IBbsRebarReader"/>.</summary>
/// <remarks>
/// Ported from <c>core/rebar_reader.py</c> and <c>core/shape_resolver.py</c> (the Revit half).
/// Only native <see cref="Autodesk.Revit.DB.Structure.Rebar"/> elements are scheduled; area and
/// path reinforcement bars (<c>RebarInSystem</c>) are not, as before.
/// </remarks>
public sealed class RevitBbsRebarReader : IBbsRebarReader
{
    private const string UnknownLevel = "Unknown Level";
    private static readonly string[] DimensionLabels = ["A", "B", "C", "D", "E"];

    private readonly IRevitDispatcher _revit;
    private readonly IProgressService _progress;

    /// <summary>Creates the reader.</summary>
    public RevitBbsRebarReader(IRevitDispatcher revit, IProgressService progress)
    {
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        _progress = progress ?? throw new ArgumentNullException(nameof(progress));
    }

    /// <inheritdoc />
    public Task<string> ActiveModelTitleAsync() =>
        _revit.RunAsync(app => app.RequireActiveDocument().Title);

    /// <inheritdoc />
    public Task<BbsFilterOptions> LoadFilterOptionsAsync(BbsParameterNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var rebars = AllRebar(doc);

            var levels = rebars.Select(r => LevelName(doc, r, names.Level))
                .Where(l => l != UnknownLevel)
                .Distinct(StringComparer.Ordinal)
                .Order(NaturalComparer.Instance)
                .ToList();
            if (levels.Count == 0)
            {
                levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                    .OrderBy(l => l.Elevation).Select(l => l.Name).ToList();
            }

            var memberTypes = rebars.Select(r => names.Member.Select(n => Text(doc, r, n)).FirstOrDefault(t => t is not null) ?? Host(doc, r).Type)
                .Distinct(StringComparer.Ordinal)
                .Order(NaturalComparer.Instance)
                .ToList();
            if (memberTypes.Count == 0)
            {
                memberTypes = ["Beam", "Column", "Slab", "Foundation", "Wall"];
            }

            var diameters = new FilteredElementCollector(doc).OfClass(typeof(RebarBarType)).Cast<RebarBarType>()
                .Select(t => DiameterMm(t))
                .Where(d => d > 0)
                .Distinct()
                .Order()
                .ToList();
            if (diameters.Count == 0)
            {
                diameters = [8, 10, 12, 16, 20, 25, 32];
            }

            return new BbsFilterOptions(levels, memberTypes, diameters);
        });
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> LoadParameterNamesAsync() =>
        _revit.RunAsync<IReadOnlyList<string>>(app =>
        {
            var doc = app.RequireActiveDocument();
            var sample = new FilteredElementCollector(doc).OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar)).FirstElement();
            if (sample is null)
            {
                return [];
            }

            return sample.Parameters.Cast<Parameter>()
                .Select(p => p.Definition?.Name)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .Order(NaturalComparer.Instance)
                .ToList();
        });

    /// <inheritdoc />
    public Task<(IReadOnlyList<RawBar> Bars, IReadOnlyList<string> Skipped)> ReadAsync(BbsScope scope, BbsParameterNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var rebars = Collect(app.ActiveUIDocument, doc, scope);
            if (rebars.Count == 0)
            {
                return ((IReadOnlyList<RawBar>)[], (IReadOnlyList<string>)[]);
            }

            // Lock one parameter per value for the whole run, chosen from a sample.
            var sample = rebars.Take(ParameterChoice.SampleSize).ToList();
            string? Pick(IReadOnlyList<string> candidates, Func<Element, string, bool> has) =>
                ParameterChoice.Best(candidates, sample.Count, name => sample.Count(r => has(r, name)));

            var chosen = new
            {
                Level = Pick(names.Level, (r, n) => LevelFrom(doc, r, n) is not null),
                Length = Pick(names.Length, (r, n) => Double(r, n) is not null),
                Quantity = Pick(names.Quantity, (r, n) => Integer(r, n) is not null),
                Shape = Pick(names.Shape, (r, n) => Text(doc, r, n) is not null),
                Member = Pick(names.Member, (r, n) => Text(doc, r, n) is not null),
                Detail = Pick(names.Detail, (r, n) => Text(doc, r, n) is not null),
                Mark = Pick(names.Mark, (r, n) => Text(doc, r, n) is not null),
                Type = Pick(names.Type, (r, n) => Text(doc, r, n) is not null),
            };
            FileLog.Info($"BBS Generator parameters: level={chosen.Level}, length={chosen.Length}, qty={chosen.Quantity}, shape={chosen.Shape}, member={chosen.Member}, detail={chosen.Detail}, mark={chosen.Mark}, type={chosen.Type}");

            return _progress.Run("BBS Generator", progress =>
            {
                progress.SetTotal(rebars.Count);
                var bars = new List<RawBar>(rebars.Count);
                var skipped = new List<string>();
                for (var i = 0; i < rebars.Count; i++)
                {
                    progress.CancellationToken.ThrowIfCancellationRequested();
                    progress.Report(i, $"Reading bar {i + 1} of {rebars.Count}...");
                    var rebar = rebars[i];
                    try
                    {
                        bars.Add(ReadOne(doc, rebar, chosen.Level, chosen.Length, chosen.Quantity, chosen.Shape, chosen.Member, chosen.Detail, chosen.Mark, chosen.Type));
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                    {
                        // One unreadable bar must not lose the schedule; it is listed for the user.
                        FileLog.Info($"BBS Generator: rebar {rebar.Id.Value} skipped: {ex.Message}");
                        skipped.Add(string.Create(CultureInfo.InvariantCulture, $"⚠ Skipped element {rebar.Id.Value}: {ex.Message}"));
                    }
                }

                return ((IReadOnlyList<RawBar>)bars, (IReadOnlyList<string>)skipped);
            }, showAfterItems: 200);
        });
    }

    private static List<Autodesk.Revit.DB.Structure.Rebar> AllRebar(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar)).Cast<Autodesk.Revit.DB.Structure.Rebar>().ToList();

    private static List<Autodesk.Revit.DB.Structure.Rebar> Collect(UIDocument? uiDoc, Document doc, BbsScope scope) => scope switch
    {
        BbsScope.ActiveView => new FilteredElementCollector(doc, (doc.ActiveView ?? throw new InvalidOperationException("There is no active view.")).Id)
            .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar)).Cast<Autodesk.Revit.DB.Structure.Rebar>().ToList(),
        BbsScope.Selection => (uiDoc?.Selection.GetElementIds() ?? [])
            .Select(doc.GetElement).OfType<Autodesk.Revit.DB.Structure.Rebar>().ToList(),
        _ => AllRebar(doc),
    };

    private static RawBar ReadOne(
        Document doc, Autodesk.Revit.DB.Structure.Rebar rebar,
        string? levelParam, string? lengthParam, string? quantityParam, string? shapeParam,
        string? memberParam, string? detailParam, string? markParam, string? typeParam)
    {
        var host = Host(doc, rebar);
        var diameter = DiameterMm(doc.GetElement(rebar.GetTypeId()));

        // The shape element carries the family name ("M_Rebar Shape 51"); a text in the shape
        // parameter, when set, overrides it (the pyRevit tool's display override).
        var shape = doc.GetElement(rebar.GetShapeId()) as RebarShape;
        var shapeName = (shapeParam is null ? null : Text(doc, rebar, shapeParam))?.Trim();
        if (string.IsNullOrEmpty(shapeName))
        {
            shapeName = shape?.Name ?? "Unknown";
        }

        var lengthFt = lengthParam is null ? null : Double(rebar, lengthParam);

        // Revit's own bar count wins over any quantity parameter, as before.
        var count = (quantityParam is null ? null : Integer(rebar, quantityParam)) ?? 1;
        var builtInCount = rebar.get_Parameter(BuiltInParameter.REBAR_ELEM_QUANTITY_OF_BARS);
        if (builtInCount is { HasValue: true })
        {
            count = builtInCount.AsInteger();
        }

        return new RawBar
        {
            ElementId = rebar.Id.Value,
            BarMark = markParam is null ? null : Mark(rebar, markParam),
            MemberName = host.Name,
            MemberType = (memberParam is null ? null : Text(doc, rebar, memberParam)) ?? host.Type,
            FloorLevel = LevelName(doc, rebar, levelParam is null ? [] : [levelParam]),
            BarTypeName = typeParam is null ? null : Mark(rebar, typeParam),
            DiameterMm = diameter,
            ShapeName = shapeName,
            Dimensions = Dimensions(rebar, shape),
            CuttingLengthMm = lengthFt is { } ft && ft != 0 ? (int)Math.Round(Length.FeetToMm(ft)) : 0,
            NumberOfBars = count,
            BarDetail = (detailParam is null ? null : Text(doc, rebar, detailParam)) ?? string.Empty,
        };
    }

    private static int DiameterMm(Element? barType)
    {
        var p = barType?.get_Parameter(BuiltInParameter.REBAR_BAR_DIAMETER);
        return p is { HasValue: true } ? (int)Math.Round(Length.FeetToMm(p.AsDouble())) : 0;
    }

    /// <summary>The host's member type word and name (its Mark, else its name).</summary>
    private static (string Type, string Name) Host(Document doc, Autodesk.Revit.DB.Structure.Rebar rebar)
    {
        var hostId = rebar.GetHostId();
        if (hostId == ElementId.InvalidElementId || doc.GetElement(hostId) is not { } host)
        {
            return ("Unknown", "Unknown");
        }

        // The pyRevit tool's category table had beams and columns swapped; fixed here.
        var type = host.BuiltInCategoryOf() switch
        {
            BuiltInCategory.OST_StructuralFraming => "Beam",
            BuiltInCategory.OST_StructuralColumns => "Column",
            BuiltInCategory.OST_Floors => "Slab",
            BuiltInCategory.OST_StructuralFoundation => "Foundation",
            BuiltInCategory.OST_Walls => "Wall",
            _ => "Unknown",
        };
        var mark = host.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
        var name = mark is { HasValue: true } ? mark.AsString() : null;
        if (string.IsNullOrEmpty(name))
        {
            name = host.Name;
        }

        return (type, name.Trim());
    }

    private static string LevelName(Document doc, Element rebar, IReadOnlyList<string> candidates)
    {
        foreach (var name in candidates)
        {
            if (LevelFrom(doc, rebar, name) is { } level)
            {
                return level;
            }
        }

        var family = rebar.get_Parameter(BuiltInParameter.FAMILY_LEVEL_PARAM);
        if (family is { HasValue: true } && doc.GetElement(family.AsElementId()) is { } familyLevel)
        {
            return familyLevel.Name;
        }

        return UnknownLevel;
    }

    private static string? LevelFrom(Document doc, Element rebar, string name)
    {
        var p = Find(rebar, name);
        if (p is not { HasValue: true })
        {
            return null;
        }

        return p.StorageType switch
        {
            StorageType.ElementId => doc.GetElement(p.AsElementId())?.Name,
            StorageType.String => string.IsNullOrWhiteSpace(p.AsString()) ? null : p.AsString().Trim(),
            _ => null,
        };
    }

    /// <summary>
    /// The parameter called <paramref name="name"/>: a built-in parameter when the name is one
    /// ("SCHEDULE_LEVEL_PARAM"), else by display name.
    /// </summary>
    private static Parameter? Find(Element element, string name)
    {
        if (name.Contains('_', StringComparison.Ordinal)
            && name.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_')
            && Enum.TryParse<BuiltInParameter>(name, ignoreCase: false, out var builtIn))
        {
            return element.get_Parameter(builtIn);
        }

        return element.LookupParameter(name);
    }

    /// <summary>Text of a text, element or integer parameter; null when empty or missing.</summary>
    private static string? Text(Document doc, Element element, string name)
    {
        var p = Find(element, name);
        if (p is not { HasValue: true })
        {
            return null;
        }

        var value = p.StorageType switch
        {
            StorageType.String => p.AsString(),
            StorageType.ElementId => doc.GetElement(p.AsElementId())?.Name,
            StorageType.Integer => p.AsInteger().ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>Bar mark or bar type: non-blank text, or an integer.</summary>
    private static string? Mark(Element element, string name)
    {
        var p = Find(element, name);
        if (p is not { HasValue: true })
        {
            return null;
        }

        return p.StorageType switch
        {
            StorageType.String => string.IsNullOrWhiteSpace(p.AsString()) ? null : p.AsString().Trim(),
            StorageType.Integer => p.AsInteger().ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    private static double? Double(Element element, string name)
    {
        var p = Find(element, name);
        return p is { HasValue: true, StorageType: StorageType.Double } ? p.AsDouble() : null;
    }

    private static int? Integer(Element element, string name)
    {
        var p = Find(element, name);
        return p is { HasValue: true } ? p.StorageType switch
        {
            StorageType.Integer => p.AsInteger(),
            StorageType.Double => (int)p.AsDouble(),
            _ => null,
        } : null;
    }

    /// <summary>
    /// Dimensions A–E in mm. Order: the rebar instance (where Revit keeps the scheduled values),
    /// then the shape element for any label still missing, then, if fewer than two were found,
    /// any shape parameter whose name ends in "_A", "-B", " C" and so on.
    /// </summary>
    /// <remarks>
    /// The pyRevit tool read the shape first, but its shape lookup (<c>GetRebarShape</c>) does not
    /// exist in the API, so in practice it read the instance only; instance first keeps those
    /// results. Its last pass (<c>RebarBendData.GetSegmentLengths</c>) does not exist either and is
    /// not ported.
    /// </remarks>
    private static Dictionary<string, int> Dimensions(Element rebar, RebarShape? shape)
    {
        var dims = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var source in new Element?[] { rebar, shape })
        {
            if (source is null)
            {
                continue;
            }

            foreach (var label in DimensionLabels)
            {
                if (!dims.ContainsKey(label) && DimensionFrom(source, label) is { } mm)
                {
                    dims[label] = mm;
                }
            }
        }

        if (shape is not null && dims.Count < 2)
        {
            foreach (Parameter p in shape.Parameters)
            {
                var name = p.Definition?.Name?.Trim() ?? string.Empty;
                string? label = null;
                if (DimensionLabels.Contains(name.ToUpperInvariant()))
                {
                    label = name.ToUpperInvariant();
                }
                else if (name.Length > 1 && name[^2] is '_' or '-' or ' ' && DimensionLabels.Contains(char.ToUpperInvariant(name[^1]).ToString()))
                {
                    label = char.ToUpperInvariant(name[^1]).ToString();
                }

                if (label is not null && !dims.ContainsKey(label) && p is { HasValue: true, StorageType: StorageType.Double })
                {
                    var mm = (int)Math.Round(Length.FeetToMm(p.AsDouble()));
                    if (mm > 0)
                    {
                        dims[label] = mm;
                    }
                }
            }
        }

        return dims;
    }

    private static int? DimensionFrom(Element element, string label)
    {
        // Parameter names seen for a shape dimension across templates and content.
        string[] variants = [label, "Rebar " + label, "Bar " + label, "Dimension " + label, label + " Length", "Schedule " + label];
        foreach (var name in variants)
        {
            var p = element.LookupParameter(name);
            if (p is { HasValue: true, StorageType: StorageType.Double })
            {
                var mm = (int)Math.Round(Length.FeetToMm(p.AsDouble()));
                if (mm > 0)
                {
                    return mm;
                }
            }
        }

        return null;
    }
}
