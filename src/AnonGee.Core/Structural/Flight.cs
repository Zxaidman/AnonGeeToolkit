namespace AnonGee.Core.Structural;

/// <summary>
/// One flight of stairs, solved. Every number is millimetres except <see cref="Risers"/>.
/// Ported from <c>rc_automation/flight.py</c>.
/// </summary>
/// <remarks>
/// A flight has to land exactly on the floor above, so the sheet's riser is a nominal and
/// the riser built is the rise divided by a whole number of steps. <c>n</c> risers have
/// <c>n - 1</c> treads: the last riser lands on the floor slab.
/// </remarks>
/// <param name="Risers">How many risers.</param>
/// <param name="RiserMm">The riser actually built.</param>
/// <param name="TreadMm">The going per tread.</param>
/// <param name="RunMm">Plan length of the flight.</param>
/// <param name="RiseMm">Floor to floor.</param>
/// <param name="WidthMm">Flight width.</param>
/// <param name="WaistMm">Waist thickness, perpendicular to the slope.</param>
/// <param name="NominalRiserMm">The riser the sheet asked for.</param>
public sealed record Flight(int Risers, double RiserMm, double TreadMm, double RunMm, double RiseMm, double WidthMm, double WaistMm, double NominalRiserMm)
{
    /// <summary>A flight with fewer risers is a step, not a staircase.</summary>
    public const int MinimumRisers = 2;

    /// <summary>Beyond this the sheet is describing something that is not one flight.</summary>
    public const int MaximumRisers = 60;

    /// <summary><c>Risers - 1</c>: the last riser lands on the floor and has no tread.</summary>
    public int Treads => Risers - 1;

    /// <summary>How far the waist's top line climbs: one riser short of the floor.</summary>
    public double WaistTopRiseMm => RiseMm - RiserMm;

    /// <summary>The triangular bit above the waist, for all the steps (half a box per step).</summary>
    public double StepVolumeM3 => 0.5 * TreadMm * RiserMm * WidthMm * Treads / 1.0e9;

    /// <summary>Slope length by waist thickness by width.</summary>
    public double WaistVolumeM3 => SlopeLengthMm * WaistMm * WidthMm / 1.0e9;

    /// <summary>The waist's length along the slope.</summary>
    public double SlopeLengthMm => Math.Sqrt((RunMm * RunMm) + (WaistTopRiseMm * WaistTopRiseMm));

    /// <summary>Waist and steps together.</summary>
    public double VolumeM3 => WaistVolumeM3 + StepVolumeM3;

    /// <summary>The flight's pitch.</summary>
    public double PitchDegrees => RunMm <= 0 ? 90.0 : Math.Atan2(WaistTopRiseMm, RunMm) * 180.0 / Math.PI;

    /// <summary>The internal corners (along, up), where the waist line runs.</summary>
    public IReadOnlyList<(double Along, double Up)> CornersMm() =>
        Enumerable.Range(0, Risers).Select(i => (i * TreadMm, i * RiserMm)).ToList();

    /// <summary>One right triangle per tread: (along0, up0, along1, up1).</summary>
    public IReadOnlyList<(double Along0, double Up0, double Along1, double Up1)> StepsMm() =>
        Enumerable.Range(0, Treads).Select(i => (i * TreadMm, i * RiserMm, (i + 1) * TreadMm, (i + 1) * RiserMm)).ToList();

    /// <summary>
    /// Solves a flight, or returns null and why. <paramref name="availableMm"/> is how far
    /// apart the two grid intersections are: it does not set the run, but a flight that
    /// needs more is reported.
    /// </summary>
    public static (Flight? Flight, IReadOnlyList<ScheduleIssue> Issues) Solve(
        double? riseMm, StairTypeSizes sizes, string sheet = "", int? row = null, string mark = "", double? availableMm = null)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        var issues = new List<ScheduleIssue>();
        var label = string.IsNullOrEmpty(mark) ? "this stair" : mark;
        var width = Positive(sizes.WidthMm);
        var waist = Positive(sizes.WaistMm);
        var tread = Positive(sizes.TreadMm);
        var nominal = Positive(sizes.RiserMm);

        var missing = new[] { ("Width", width), ("Waist", waist), ("Tread", tread), ("Riser", nominal) }
            .Where(p => p.Item2 is null).Select(p => p.Item1).ToList();
        if (missing.Count > 0)
        {
            issues.Add(ScheduleIssue.Error($"{label} needs {string.Join(" and ", missing)} on the types sheet, and it is blank.", sheet, row, missing[0]));
            return (null, issues);
        }

        if (riseMm is null or <= 0)
        {
            issues.Add(ScheduleIssue.Error($"{label} rises {ScheduleText.G(riseMm ?? 0.0)} mm — its two levels are the same height, or the wrong way round.", sheet, row, "Level"));
            return (null, issues);
        }

        var risers = (int)Math.Round(riseMm.Value / nominal!.Value, MidpointRounding.ToEven);
        if (risers < MinimumRisers)
        {
            issues.Add(ScheduleIssue.Error($"{label} works out at {risers} riser(s) over {ScheduleText.G(riseMm.Value)} mm, which is a step rather than a flight.", sheet, row, "TopLevel"));
            return (null, issues);
        }

        if (risers > MaximumRisers)
        {
            issues.Add(ScheduleIssue.Error($"{label} works out at {risers} risers in one flight. Split it at a landing — two rows sharing a mark, with a blank row after them.", sheet, row, "TopLevel"));
            return (null, issues);
        }

        var riser = riseMm.Value / risers;
        var run = (risers - 1) * tread!.Value;
        var flight = new Flight(risers, riser, tread.Value, run, riseMm.Value, width!.Value, waist!.Value, nominal.Value);

        if (Math.Abs(riser - nominal.Value) > 0.5)
        {
            issues.Add(ScheduleIssue.Info(
                $"{label}: {risers} risers of {ScheduleText.Fixed(riser, 1)} mm, not the {ScheduleText.G(nominal.Value)} mm asked for — a flight has to land exactly on the floor, so the rise is divided by a whole number of steps.",
                sheet, row, "Riser"));
        }

        if (availableMm is > 0 && run > availableMm.Value + 1.0)
        {
            issues.Add(ScheduleIssue.Warning(
                $"{label} needs {ScheduleText.F0(run)} mm of run and its two grids are {ScheduleText.F0(availableMm.Value)} mm apart, so it overshoots by {ScheduleText.F0(run - availableMm.Value)} mm. "
                + "It is built as the sheet describes — the grids, the tread or the landing is what needs changing.",
                sheet, row, "ToGridX"));
        }

        return (flight, issues);
    }

    private static double? Positive(double? value) => value is > 0 ? value : null;
}
