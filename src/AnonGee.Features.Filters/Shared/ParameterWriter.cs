using AnonGee.Core.Filters.Parameters;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Filters.Shared;

/// <summary>Carries out a <see cref="ParameterWrite"/> plan. Inside a transaction, on Revit's thread.</summary>
public static class ParameterWriter
{
    /// <summary>Writes <paramref name="plan"/> to <paramref name="parameter"/>.</summary>
    /// <returns>Null when written, else why not.</returns>
    public static string? Apply(Parameter parameter, ParameterWrite plan)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        ArgumentNullException.ThrowIfNull(plan);
        try
        {
            var written = plan.Kind switch
            {
                ParameterWriteKind.Refused => false,
                ParameterWriteKind.Text => parameter.Set(plan.Text),
                ParameterWriteKind.Whole => parameter.Set(checked((int)(plan.Whole ?? 0))),
                ParameterWriteKind.Real => parameter.Set(plan.Real ?? 0.0),
                ParameterWriteKind.Reference => parameter.Set(plan.Whole is null or -1 ? ElementId.InvalidElementId : new ElementId(plan.Whole.Value)),
                ParameterWriteKind.ValueString => SetValueString(parameter, plan),
                _ => false,
            };
            if (plan.Kind == ParameterWriteKind.Refused)
            {
                return plan.Error;
            }

            return written ? null : $"Revit would not take '{plan.Text}'";
        }
        catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or OverflowException)
        {
            return $"Set failed: {ex.Message}";
        }
    }

    // Revit's own parsing first ("1200 mm" on a length); a plain number, in internal units,
    // when Revit cannot read the text. The Python tools did the same.
    private static bool SetValueString(Parameter parameter, ParameterWrite plan)
    {
        if (parameter.SetValueString(plan.Text))
        {
            return true;
        }

        return parameter.StorageType switch
        {
            StorageType.Integer when plan.Whole is { } whole => parameter.Set(checked((int)whole)),
            StorageType.Double when plan.Real is { } real => parameter.Set(real),
            _ => false,
        };
    }
}
