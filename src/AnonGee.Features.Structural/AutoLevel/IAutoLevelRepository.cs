using AnonGee.Core.Levels;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Structural.AutoLevel;

/// <summary>A plan-view family type new levels can be given views of.</summary>
/// <param name="Id">ViewFamilyType id.</param>
/// <param name="Name">Type name.</param>
/// <param name="Family">FloorPlan, CeilingPlan or StructuralPlan.</param>
public sealed record ViewTypeInfo(long Id, string Name, string Family)
{
    /// <summary>"Structural Plan  ·  StructuralPlan": the label shown and remembered in settings.</summary>
    public string Label => $"{Name}  ·  {Family}";
}

/// <summary>A plan view template.</summary>
/// <param name="Id">Template view id.</param>
/// <param name="Name">Template name.</param>
public sealed record ViewTemplateInfo(long Id, string Name);

/// <summary>A CAD file imported or linked into the model.</summary>
/// <param name="Name">CAD type name.</param>
/// <param name="Path">Full path of the linked file, or empty for an import (its file is not known).</param>
public sealed record CadLinkInfo(string Name, string Path);

/// <summary>The model's levels and everything the window offers alongside them.</summary>
/// <param name="Document">The model the data came from.</param>
/// <param name="Title">Model title.</param>
/// <param name="Levels">Every level, lowest first.</param>
/// <param name="ViewTypes">Plan-view family types.</param>
/// <param name="ViewTemplates">Plan-view templates.</param>
/// <param name="CadLinks">CAD links with a readable file.</param>
public sealed record LevelSnapshot(
    DocumentKey Document,
    string Title,
    IReadOnlyList<ExistingLevel> Levels,
    IReadOnlyList<ViewTypeInfo> ViewTypes,
    IReadOnlyList<ViewTemplateInfo> ViewTemplates,
    IReadOnlyList<CadLinkInfo> CadLinks);

/// <summary>Where <see cref="IAutoLevelRepository.ScanTextAsync"/> reads annotation from.</summary>
public enum TextScope
{
    /// <summary>Text notes and spot elevations in the active view.</summary>
    ActiveView,

    /// <summary>The current Revit selection.</summary>
    Selection,

    /// <summary>Every text note and spot elevation in the model.</summary>
    Document,
}

/// <summary>An elevation Revit already knows exactly (a spot elevation): no parsing needed.</summary>
/// <param name="ElevationMm">Millimetres.</param>
/// <param name="Source">"Spot elevation".</param>
public sealed record ExactElevation(double ElevationMm, string Source);

/// <summary>Annotation read out of the model.</summary>
/// <param name="Entries">Text for the detector, with positions projected onto the view's up direction.</param>
/// <param name="Exact">Spot elevations.</param>
/// <param name="Origin">What was read ("Section 1", "Whole model", "Selection (4 element(s))").</param>
/// <param name="Note">"12 text note(s), 2 spot elevation(s)".</param>
public sealed record TextScan(IReadOnlyList<TextEntry> Entries, IReadOnlyList<ExactElevation> Exact, string Origin, string Note);

/// <summary>What Apply did.</summary>
/// <param name="Created">Levels created.</param>
/// <param name="Renamed">Levels renamed.</param>
/// <param name="Moved">Levels moved.</param>
/// <param name="Deleted">Levels deleted.</param>
/// <param name="Views">Plan views created.</param>
/// <param name="Errors">Items Revit refused; the rest still went ahead.</param>
/// <param name="Warnings">Things worth a look (dependent elements deleted, Revit warnings).</param>
public sealed record LevelApplyReport(
    int Created, int Renamed, int Moved, int Deleted, int Views,
    IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

/// <summary>
/// Everything the Auto Level window needs from Revit, as plain data. The view model uses only
/// this interface, so it never touches the Revit API and can be tested with a fake.
/// </summary>
public interface IAutoLevelRepository
{
    /// <summary>Reads the active model's levels, plan view types, templates and CAD links.</summary>
    Task<LevelSnapshot> LoadAsync();

    /// <summary>Reads annotation text (and spot elevations) from the model.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    /// <exception cref="System.InvalidOperationException">Nothing to read (no selection, no active view); the message says why.</exception>
    Task<TextScan> ScanTextAsync(DocumentKey document, TextScope scope);

    /// <summary>Writes <paramref name="changes"/> as one undo step.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<LevelApplyReport> ApplyAsync(DocumentKey document, LevelChangeSet changes);

    /// <summary>Selects the given levels in Revit. Returns how many were selected.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<int> SelectAsync(DocumentKey document, IReadOnlyCollection<long> levelIds);

    /// <summary>Opens a plan view of the level (a floor plan if there is one).</summary>
    /// <returns>The opened view's name, or null when the level has no plan view.</returns>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<string?> OpenPlanAsync(DocumentKey document, long levelId);
}
