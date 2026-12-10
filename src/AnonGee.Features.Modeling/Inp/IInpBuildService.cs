using AnonGee.Core.Inp;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Modeling.Inp;

/// <summary>Which of the two .inp tools the window is: they share everything but their defaults.</summary>
public enum InpTool
{
    /// <summary>Core › BIM Generation: the user picks the three base types; levels are renamed to the pattern.</summary>
    BimGeneration,

    /// <summary>Core › FramewinToBIM: concrete types are picked automatically, and a BOQ workbook follows the build.</summary>
    Framewin,
}

/// <summary>One loaded type, as a combo box lists it.</summary>
/// <param name="Id">Its element id.</param>
/// <param name="Label">"Family : Type", or the type name.</param>
public sealed record InpTypeChoice(long Id, string Label)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>What the open model offers the .inp tools.</summary>
/// <param name="Document">The model these lists belong to.</param>
/// <param name="Title">Its title.</param>
/// <param name="Columns">Structural column types.</param>
/// <param name="Beams">Structural framing types.</param>
/// <param name="Floors">Floor types.</param>
/// <param name="ConcreteColumn">The concrete column type FramewinToBIM would pick, or null.</param>
/// <param name="ConcreteBeam">The concrete beam type, or null.</param>
/// <param name="ConcreteFloor">The best floor type (concrete first), or null when there are none.</param>
/// <param name="FloorIsConcrete">Whether <paramref name="ConcreteFloor"/> really is concrete.</param>
public sealed record InpModelInfo(
    DocumentKey Document,
    string Title,
    IReadOnlyList<InpTypeChoice> Columns,
    IReadOnlyList<InpTypeChoice> Beams,
    IReadOnlyList<InpTypeChoice> Floors,
    InpTypeChoice? ConcreteColumn,
    InpTypeChoice? ConcreteBeam,
    InpTypeChoice? ConcreteFloor,
    bool FloorIsConcrete);

/// <summary>Everything one build needs. Plain data: the plan was made off Revit's thread.</summary>
/// <param name="Document">The model the plan was made for; the build refuses any other.</param>
/// <param name="Tool">Which tool is building (the undo name).</param>
/// <param name="Plan">The levels, columns, beams and slabs to build.</param>
/// <param name="Options">Naming and behaviour.</param>
/// <param name="ColumnTypeId">Base column type, duplicated per section.</param>
/// <param name="BeamTypeId">Base beam type, duplicated per section.</param>
/// <param name="FloorTypeId">Base floor type, duplicated per thickness; null skips slabs.</param>
public sealed record InpBuildRequest(DocumentKey Document, InpTool Tool, InpPlan Plan, InpBuildOptions Options, long ColumnTypeId, long BeamTypeId, long? FloorTypeId);

/// <summary>Created / updated / skipped, for one kind of element.</summary>
/// <param name="Created">New elements.</param>
/// <param name="Updated">Elements already there (matched by their Comments key) brought up to date.</param>
/// <param name="Skipped">Rows that could not be built.</param>
public sealed record InpCounts(int Created, int Updated, int Skipped)
{
    /// <summary>"created 4, updated 0, skipped 0".</summary>
    public override string ToString() => $"created {Created}, updated {Updated}, skipped {Skipped}";
}

/// <summary>What a build did.</summary>
/// <param name="LevelsCreated">Levels made.</param>
/// <param name="LevelsRenamed">Existing levels given the pattern's name.</param>
/// <param name="Columns">Columns.</param>
/// <param name="Beams">Beams.</param>
/// <param name="Slabs">Slabs (an update deletes and recreates the slab).</param>
/// <param name="Joined">Joins made.</param>
/// <param name="JoinsFailed">Joins Revit refused.</param>
/// <param name="Notes">What was decided along the way.</param>
/// <param name="Warnings">Warnings Revit raised, collected rather than shown.</param>
public sealed record InpBuildResult(
    int LevelsCreated, int LevelsRenamed, InpCounts Columns, InpCounts Beams, InpCounts Slabs, int Joined, int JoinsFailed,
    IReadOnlyList<string> Notes, IReadOnlyList<string> Warnings);

/// <summary>The .inp tools' access to the model. Every call goes through the Revit dispatcher.</summary>
public interface IInpBuildService
{
    /// <summary>The open model's types, and the concrete ones FramewinToBIM would pick.</summary>
    Task<InpModelInfo> ReadModelAsync();

    /// <summary>
    /// Builds the plan as one undo step: levels, then columns, beams and slabs, then joins.
    /// Idempotent: elements carry a key in Comments and a second run updates rather than duplicates.
    /// </summary>
    /// <exception cref="ModelChangedException">The open model is not the one the plan was made for.</exception>
    Task<InpBuildResult> BuildAsync(InpBuildRequest request);

    /// <summary>Reads every structural column, beam and floor for the bill of quantities. Read-only.</summary>
    Task<IReadOnlyList<TakeOffItem>> TakeOffAsync(DocumentKey document);
}
