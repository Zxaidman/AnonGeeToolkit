using AnonGee.Core.Units;

namespace AnonGee.Core.Columns;

/// <summary>How Rotate Column turns the ticked columns.</summary>
public enum RotationMode
{
    /// <summary>Every column turns by the same angle.</summary>
    TurnBy,

    /// <summary>Every column ends at the same angle.</summary>
    SetTo,

    /// <summary>Row by row, the n-th column turns n × (360° / count): the original tool's rule.</summary>
    Step,
}

/// <summary>A column as Rotate Column sees it.</summary>
/// <param name="Id">Element id.</param>
/// <param name="X">Plan X of its axis, feet; null when it has no location.</param>
/// <param name="Y">Plan Y of its axis, feet.</param>
/// <param name="AngleDegrees">Its rotation now, in [0, 360).</param>
public sealed record ColumnState(long Id, double? X, double? Y, double AngleDegrees);

/// <summary>What Rotate Column will do to one column.</summary>
/// <param name="Id">Element id.</param>
/// <param name="FromDegrees">Rotation now, in [0, 360).</param>
/// <param name="ToDegrees">Rotation after, in [0, 360).</param>
/// <param name="TurnDegrees">The turn applied, counter-clockwise; 0 when it is already there.</param>
public sealed record ColumnTurn(long Id, double FromDegrees, double ToDegrees, double TurnDegrees)
{
    /// <summary>True when the column does not move.</summary>
    public bool IsUnchanged => Math.Abs(TurnDegrees) < ColumnRotation.ToleranceDegrees;
}

/// <summary>The rules of Rotate Column for any number of columns. Pure, so the preview is the run.</summary>
public static class ColumnRotation
{
    /// <summary>Turns smaller than this are treated as none.</summary>
    public const double ToleranceDegrees = 1e-6;

    /// <summary>Plans the turn of every column with a location; columns without one are left out.</summary>
    /// <param name="columns">The ticked columns.</param>
    /// <param name="mode">The rule.</param>
    /// <param name="angleDegrees">The angle of <see cref="RotationMode.TurnBy"/> or <see cref="RotationMode.SetTo"/>; ignored by Step.</param>
    public static IReadOnlyList<ColumnTurn> Plan(IReadOnlyList<ColumnState> columns, RotationMode mode, double angleDegrees)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (!double.IsFinite(angleDegrees))
        {
            throw new ArgumentOutOfRangeException(nameof(angleDegrees), "The angle must be a number.");
        }

        var placed = columns.Where(c => c.X is not null && c.Y is not null).ToList();
        if (placed.Count == 0)
        {
            return [];
        }

        return mode switch
        {
            RotationMode.TurnBy => placed.Select(c => Turn(c, angleDegrees)).ToList(),
            RotationMode.SetTo => placed.Select(c => Turn(c, Shortest(angleDegrees - c.AngleDegrees))).ToList(),
            _ => SequentialRotation.Plan(placed, c => (c.X!.Value, c.Y!.Value))
                .Select(step => Turn(step.Item, step.AngleDegrees))
                .ToList(),
        };
    }

    private static ColumnTurn Turn(ColumnState column, double turn)
    {
        var to = Angle.NormalizeDegrees(column.AngleDegrees + turn);
        // A full turn (Step's last column) leaves the column as it was.
        var effective = Math.Abs(Shortest(turn)) < ToleranceDegrees ? 0.0 : turn;
        return new ColumnTurn(column.Id, Angle.NormalizeDegrees(column.AngleDegrees), to, effective);
    }

    /// <summary>The same turn as <paramref name="degrees"/>, in (-180, 180].</summary>
    private static double Shortest(double degrees)
    {
        var d = Angle.NormalizeDegrees(degrees);
        return d > 180.0 ? d - 360.0 : d;
    }
}
