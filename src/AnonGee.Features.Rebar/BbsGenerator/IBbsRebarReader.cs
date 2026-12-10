using AnonGee.Core.Rebar;

namespace AnonGee.Features.Rebar.BbsGenerator;

/// <summary>Which rebar the schedule reads.</summary>
public enum BbsScope
{
    /// <summary>Every rebar in the model.</summary>
    WholeModel,

    /// <summary>Rebar visible in the active view.</summary>
    ActiveView,

    /// <summary>The selected rebar.</summary>
    Selection,
}

/// <summary>
/// Candidate parameter names for each value the schedule reads, in priority order. Before each
/// run one name per value is chosen from a sample of bars (see <see cref="ParameterChoice.Best"/>).
/// </summary>
/// <param name="Mark">Bar mark.</param>
/// <param name="Type">Bar type text.</param>
/// <param name="Level">Level; "SCHEDULE_LEVEL_PARAM" (and any other built-in parameter name) reads the built-in.</param>
/// <param name="Length">Cutting length of one bar.</param>
/// <param name="Quantity">Number of bars (Revit's own quantity overrides it when present).</param>
/// <param name="Shape">Shape name override (text or element).</param>
/// <param name="Member">Member type override.</param>
/// <param name="Detail">Detail text.</param>
public sealed record BbsParameterNames(
    IReadOnlyList<string> Mark,
    IReadOnlyList<string> Type,
    IReadOnlyList<string> Level,
    IReadOnlyList<string> Length,
    IReadOnlyList<string> Quantity,
    IReadOnlyList<string> Shape,
    IReadOnlyList<string> Member,
    IReadOnlyList<string> Detail);

/// <summary>Values offered by the scope filters.</summary>
/// <param name="Levels">Level names found on rebar (or every model level when none carries one).</param>
/// <param name="MemberTypes">Member types found on rebar.</param>
/// <param name="Diameters">Bar diameters (mm) of the model's bar types.</param>
public sealed record BbsFilterOptions(IReadOnlyList<string> Levels, IReadOnlyList<string> MemberTypes, IReadOnlyList<int> Diameters);

/// <summary>Reads rebar from the active model for the BBS Generator. View models use this, never the Revit API.</summary>
public interface IBbsRebarReader
{
    /// <summary>Title of the active model.</summary>
    Task<string> ActiveModelTitleAsync();

    /// <summary>Lists levels, member types and diameters for the filters.</summary>
    Task<BbsFilterOptions> LoadFilterOptionsAsync(BbsParameterNames names);

    /// <summary>Every parameter name on the model's first rebar, sorted, for the parameter editor.</summary>
    Task<IReadOnlyList<string>> LoadParameterNamesAsync();

    /// <summary>Reads every rebar in <paramref name="scope"/>; shows a progress window for large models.</summary>
    /// <returns>The bars, and a line per element that could not be read.</returns>
    Task<(IReadOnlyList<RawBar> Bars, IReadOnlyList<string> Skipped)> ReadAsync(BbsScope scope, BbsParameterNames names);
}
