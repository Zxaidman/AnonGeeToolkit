using Autodesk.Revit.DB;

namespace AnonGee.Revit.Elements;

/// <summary>A unit a number is shown in: Revit's id and a short symbol for headers.</summary>
/// <param name="TypeId">Revit's unit id (<c>ForgeTypeId.TypeId</c>), for example "autodesk.unit.unit:millimeters-1.0.1".</param>
/// <param name="Symbol">Short symbol ("mm", "m²"), else the unit's name.</param>
public sealed record NumberUnit(string TypeId, string Symbol);

/// <summary>
/// Measured parameters (lengths, areas, angles...) as numbers in a chosen display unit, by
/// default the project's. For tools that move numbers in and out of Revit (Excel, CSV).
/// </summary>
/// <remarks>
/// <para>
/// Revit stores measured values in internal units (feet, radians). <c>AsValueString</c> and
/// <c>SetValueString</c> format and parse text in the user's culture and round to the project's
/// display precision, so they lose digits and fail on "1200.5" in a comma-decimal locale. These
/// helpers convert numbers with <see cref="UnitUtils"/> instead: exact, culture-free.
/// </para>
/// <para>Revit thread only, like every Revit API call.</para>
/// </remarks>
public static class ParameterUnits
{
    /// <summary>
    /// The project's display unit for <paramref name="parameter"/>, or null when it is not a
    /// measured value (text, integers, element ids, plain numbers).
    /// </summary>
    public static NumberUnit? ProjectUnit(Parameter parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        var spec = SpecOf(parameter);
        if (spec is null || parameter.Element?.Document is not { } document)
        {
            return null;
        }

        var unit = document.GetUnits().GetFormatOptions(spec).GetUnitTypeId();
        return new NumberUnit(unit.TypeId, Symbol(unit));
    }

    /// <summary>
    /// <paramref name="unitTypeId"/> when it is a valid unit for the parameter's measure (so a
    /// sheet exported in mm stays in mm after the project switches to m), else the project unit.
    /// </summary>
    public static NumberUnit? Resolve(Parameter parameter, string? unitTypeId)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        var spec = SpecOf(parameter);
        if (spec is null)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(unitTypeId))
        {
            var wanted = new ForgeTypeId(unitTypeId);
            if (UnitUtils.IsUnit(wanted) && UnitUtils.IsValidUnit(spec, wanted))
            {
                return new NumberUnit(wanted.TypeId, Symbol(wanted));
            }
        }

        return ProjectUnit(parameter);
    }

    /// <summary>
    /// The value of a <c>Double</c> parameter in <paramref name="unit"/> (internal units when
    /// <paramref name="unit"/> is null), or null when it has no value.
    /// </summary>
    public static double? Read(Parameter parameter, NumberUnit? unit)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        if (parameter.StorageType != StorageType.Double || !parameter.HasValue)
        {
            return null;
        }

        var raw = parameter.AsDouble();
        return unit is null ? raw : UnitUtils.ConvertFromInternalUnits(raw, new ForgeTypeId(unit.TypeId));
    }

    /// <summary>
    /// Sets a <c>Double</c> parameter from <paramref name="value"/> in <paramref name="unit"/>
    /// (internal units when null). Inside a transaction.
    /// </summary>
    /// <returns>False when the parameter is read-only, not a number, or Revit refuses the value.</returns>
    public static bool TryWrite(Parameter parameter, double value, NumberUnit? unit)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        if (parameter.IsReadOnly || parameter.StorageType != StorageType.Double || !double.IsFinite(value))
        {
            return false;
        }

        try
        {
            var raw = unit is null ? value : UnitUtils.ConvertToInternalUnits(value, new ForgeTypeId(unit.TypeId));
            return parameter.Set(raw);
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException)
        {
            return false;
        }
    }

    /// <summary>The parameter's measure (length, area...), or null when it is not measurable.</summary>
    private static ForgeTypeId? SpecOf(Parameter parameter)
    {
        if (parameter.StorageType != StorageType.Double)
        {
            return null;
        }

        var spec = parameter.Definition?.GetDataType();
        return spec is not null && !spec.Empty() && UnitUtils.IsMeasurableSpec(spec) ? spec : null;
    }

    /// <summary>The first non-empty symbol Revit offers for the unit ("mm"), else its name.</summary>
    private static string Symbol(ForgeTypeId unit)
    {
        foreach (var symbol in FormatOptions.GetValidSymbols(unit))
        {
            if (symbol is not null && !symbol.Empty())
            {
                return LabelUtils.GetLabelForSymbol(symbol);
            }
        }

        return LabelUtils.GetLabelForUnit(unit);
    }
}
