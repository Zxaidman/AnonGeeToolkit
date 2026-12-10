namespace AnonGee.Core.Bridge;

/// <summary>One thing the bridge can be asked to do.</summary>
/// <param name="Name"><c>noun.verb</c>; the verb is nearly always <c>sync</c>, because every command matches first.</param>
/// <param name="Sheet">The workbook sheet it reads, or "".</param>
/// <param name="Writes">Whether a real run touches the model (a read-only command needs no dry run and no undo step).</param>
/// <param name="Summary">One sentence saying what it does.</param>
public sealed record BridgeCommandInfo(string Name, string Sheet, bool Writes, string Summary);

/// <summary>
/// Every command the bridge knows, declared once. The HTTP route, the job folder and the
/// listener window all read this, so a command cannot work in one and be missing from another.
/// </summary>
/// <remarks>Ported from <c>bridge/registry.py</c>; declared in the order the stages were built.</remarks>
public static class BridgeRegistry
{
    /// <summary><c>bridge.echo</c>: proves the wire.</summary>
    public const string Echo = "bridge.echo";

    /// <summary><c>levels.sync</c>.</summary>
    public const string Levels = "levels.sync";

    /// <summary><c>grids.sync</c>.</summary>
    public const string Grids = "grids.sync";

    /// <summary><c>footings.sync</c>.</summary>
    public const string Footings = "footings.sync";

    /// <summary><c>columns.sync</c>.</summary>
    public const string Columns = "columns.sync";

    /// <summary><c>beams.sync</c>.</summary>
    public const string Beams = "beams.sync";

    /// <summary><c>slabs.sync</c>.</summary>
    public const string Slabs = "slabs.sync";

    /// <summary><c>stairs.sync</c>.</summary>
    public const string Stairs = "stairs.sync";

    /// <summary><c>naming.refresh</c>: the first command that answers into a sheet rather than a model.</summary>
    public const string Naming = "naming.refresh";

    /// <summary>Every declared command, in declaration order.</summary>
    public static IReadOnlyList<BridgeCommandInfo> All { get; } =
    [
        new(Echo, string.Empty, false, "Answer with what was asked, and what the model is. Touches nothing — the job a first run should be."),
        new(Levels, "LEVELS", true, "Match the LEVELS sheet against the model's levels, then create, modify or leave each one alone."),
        new(Grids, "GRIDS", true, "Match the GRIDS sheet against the model's grids, then create, modify or leave each one alone."),
        new(Footings, "FOOTING_PLACEMENT", true, "Create the pad footings the placement sheet lists, as structural floors so an arbitrary outline can be drawn."),
        new(Columns, "COLUMN_PLACEMENT", true, "Create the structural columns the placement sheet lists, one per storey, between the base and top levels it names."),
        new(Beams, "BEAM_PLACEMENT", true, "Create the structural framing the placement sheet lists, between the grid intersections it names."),
        new(Slabs, "SLAB_PLACEMENT", true, "Create the floor slabs the placement sheet lists, from the outline each one carries."),
        new(Stairs, "STAIR_PLACEMENT", true, "Create the RC stairs the placement sheet lists as real Revit stairs, one flight per row."),
        new(Naming, "NAMING", false, "Rewrite the NAMING sheet's Example, Fields and What it names columns from the patterns beside them, so the sheet cannot disagree with itself."),
    ];

    /// <summary>The command called <paramref name="name"/> (trimmed), or null.</summary>
    public static BridgeCommandInfo? Get(string? name)
    {
        var wanted = (name ?? string.Empty).Trim();
        return All.FirstOrDefault(c => c.Name == wanted);
    }

    /// <summary>Every command name, sorted: what the UI lists and a rejection names.</summary>
    public static IReadOnlyList<string> Known() => All.Select(c => c.Name).Order(StringComparer.Ordinal).ToList();
}
