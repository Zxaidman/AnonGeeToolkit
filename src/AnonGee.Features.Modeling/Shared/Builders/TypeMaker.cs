using AnonGee.Core.Diagnostics;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>The outcome of <see cref="TypeMaker.Duplicate"/>.</summary>
/// <param name="Symbol">The type to use, or null when none could be made.</param>
/// <param name="Made">True only when a new type was created; only then may the caller size it.</param>
/// <param name="Note">What happened when it was not the plain first choice, or why it failed.</param>
public sealed record DuplicateResult(FamilySymbol? Symbol, bool Made, string Note);

/// <summary>
/// Duplicates and sizes loaded family types, and says exactly what happened when Revit
/// refuses, in Revit's own words.
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/typemaker.py</c>; the naming rules (<see cref="TypeNaming"/>)
/// are in Core. Nothing here opens a transaction; duplicating and sizing need the caller's.</para>
/// <para>Two rules learnt the hard way (BUG-31): a failure must carry Revit's exception text,
/// not just the name that was wanted; and only a type this call <i>made</i> may be sized,
/// because sizing an existing type resizes every element already using it.</para>
/// </remarks>
public static class TypeMaker
{
    /// <summary>A type in <paramref name="baseSymbol"/>'s family already called <paramref name="name"/> (folded), or null.</summary>
    public static FamilySymbol? NamedSibling(Document document, FamilySymbol baseSymbol, string? name)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(baseSymbol);
        var wanted = ScheduleText.Fold(name);
        if (wanted.Length == 0)
        {
            return null;
        }

        return baseSymbol.Family.GetFamilySymbolIds()
            .Select(document.GetElement)
            .OfType<FamilySymbol>()
            .FirstOrDefault(s => ScheduleText.Fold(s.Name) == wanted);
    }

    /// <summary>
    /// True when <paramref name="symbol"/> already measures what was asked for. A name is not a
    /// size: a same-named type of the wrong size is a different type.
    /// </summary>
    /// <param name="symbol">The type to measure.</param>
    /// <param name="wanted">Parameter name candidates and the millimetres each should read; zero or null values are ignored.</param>
    /// <param name="toleranceMm">Allowed difference.</param>
    public static bool Fits(Element symbol, IEnumerable<(IReadOnlyList<string> Names, double? ValueMm)> wanted, double toleranceMm = 1.0)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        foreach (var (names, value) in wanted)
        {
            if (value is not { } mm || mm == 0)
            {
                continue;
            }

            if (Reads(symbol, names) is not { } found || Math.Abs(found - mm) > toleranceMm)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The millimetre value of the first of these length parameters that exists, or null.</summary>
    public static double? Reads(Element symbol, IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        ArgumentNullException.ThrowIfNull(names);
        foreach (var name in names)
        {
            if (symbol.LookupParameter(name) is { HasValue: true, StorageType: StorageType.Double } parameter)
            {
                return Length.FeetToMm(parameter.AsDouble());
            }
        }

        return null;
    }

    /// <summary>
    /// A type of <paramref name="baseSymbol"/>'s family named <paramref name="preferred"/>, else
    /// <paramref name="fallback"/>, else a numbered variant. A sibling already carrying the name
    /// is used as it is when <paramref name="accept"/> agrees (Made = false). Requires a transaction.
    /// </summary>
    public static DuplicateResult Duplicate(Document document, FamilySymbol? baseSymbol, string? preferred, string? fallback = null, Func<FamilySymbol, bool>? accept = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (baseSymbol is null)
        {
            return new DuplicateResult(null, false, "there is no loaded type to duplicate from");
        }

        var familyName = baseSymbol.Family?.Name is { Length: > 0 } f ? f : "this family";
        var tried = new List<string>();
        foreach (var candidate in TypeNaming.Candidates(preferred, fallback))
        {
            if (NamedSibling(document, baseSymbol, candidate.Name) is { } existing)
            {
                if (accept is not null && !accept(existing))
                {
                    tried.Add($"'{candidate.Name}' (already used by a type of a different size)");
                    continue;
                }

                return new DuplicateResult(existing, false,
                    $"'{candidate.Name}' already existed in {familyName} at the right size and was used as it is - nothing was changed on it");
            }

            try
            {
                var made = (FamilySymbol)baseSymbol.Duplicate(candidate.Name);
                var note = candidate.Reason == "preferred" ? string.Empty : $"created '{candidate.Name}' in {familyName} - {candidate.Reason}";
                return new DuplicateResult(made, true, note);
            }
            catch (RevitException ex)
            {
                tried.Add($"'{candidate.Name}' ({ex.GetType().Name}: {TypeNaming.Shorten(ex.Message)})");
            }
        }

        return new DuplicateResult(null, false,
            $"Revit would not create a type in {familyName}. Tried {(tried.Count > 0 ? string.Join("; ", tried) : "nothing usable")}. "
            + $"Load a rectangular family, or give the type a name Revit accepts — no {TypeNaming.Forbidden} characters, and not one already in that family.");
    }

    /// <summary>Sets two dimensions by the first writable parameter name of each. Never throws.</summary>
    public static (bool Width, bool Depth) Size(Element symbol, IReadOnlyList<string> widthNames, double? widthMm, IReadOnlyList<string> depthNames, double? depthMm) =>
        (SetDimension(symbol, widthNames, widthMm), SetDimension(symbol, depthNames, depthMm));

    /// <summary>Sets a length parameter (first writable of <paramref name="names"/>) in mm. Never throws.</summary>
    public static bool SetDimension(Element symbol, IEnumerable<string> names, double? valueMm)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        ArgumentNullException.ThrowIfNull(names);
        if (valueMm is not { } mm || mm == 0)
        {
            return false;
        }

        foreach (var name in names)
        {
            if (symbol.LookupParameter(name) is not { IsReadOnly: false } parameter)
            {
                continue;
            }

            try
            {
                if (parameter.Set(Length.MmToFeet(mm)))
                {
                    return true;
                }
            }
            catch (RevitException ex)
            {
                FileLog.Info($"TypeMaker: '{name}' refused {mm} mm: {ex.Message}");
            }
        }

        return false;
    }

    /// <summary>
    /// Writes the workbook's TypeMark onto the type, so the next run finds it: this is what
    /// makes a created type idempotent.
    /// </summary>
    public static bool SetTypeMark(Element symbol, string? mark)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        var parameter = symbol.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_MARK);
        return parameter is { IsReadOnly: false } && parameter.Set(mark ?? string.Empty);
    }

    /// <summary>Activates a symbol so it can be placed (and regenerates). Requires a transaction.</summary>
    public static bool Activate(Document document, FamilySymbol symbol)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(symbol);
        if (!symbol.IsActive)
        {
            symbol.Activate();
            document.Regenerate();
        }

        return true;
    }
}
