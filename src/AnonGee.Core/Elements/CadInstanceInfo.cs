namespace AnonGee.Core.Elements;

/// <summary>
/// One placed CAD file (DWG, DXF, DGN, SAT, SKP...) in a model, as plain data.
/// </summary>
/// <remarks>
/// Filled by <c>AnonGee.Revit.Elements.CadInstances.Scan</c>. One row per placed instance, so a
/// file placed in three views gives three rows with the same <see cref="TypeId"/>; group by
/// <see cref="TypeId"/> for a per-file view (Link Manager does).
/// </remarks>
/// <param name="Id">The ImportInstance's element id.</param>
/// <param name="TypeId">Its CADLinkType's element id (shared by every instance of one file).</param>
/// <param name="Name">File name as Revit shows it, for example "Ground floor.dwg".</param>
/// <param name="Extension">Lower-case file extension without the dot ("dwg"), or "" when unknown.</param>
/// <param name="IsLinked">True for a link (reloadable from the file), false for an import (copied into the model).</param>
/// <param name="IsViewSpecific">True when placed "current view only".</param>
/// <param name="OwnerViewId">The owning view's id when view-specific, else -1.</param>
/// <param name="OwnerViewName">The owning view's name when view-specific, else "".</param>
/// <param name="LevelName">The level it is placed on, or "".</param>
/// <param name="IsPinned">True when pinned.</param>
/// <param name="Workset">Workset name in a workshared model, else "".</param>
public sealed record CadInstanceInfo(
    long Id,
    long TypeId,
    string Name,
    string Extension,
    bool IsLinked,
    bool IsViewSpecific,
    long OwnerViewId,
    string OwnerViewName,
    string LevelName,
    bool IsPinned,
    string Workset)
{
    /// <summary>"Link" or "Import".</summary>
    public string KindText => IsLinked ? "Link" : "Import";

    /// <summary>"View: Level 1" for a view-specific instance, "Model (3D)" otherwise.</summary>
    public string PlacementText => IsViewSpecific ? $"View: {OwnerViewName}" : "Model (3D)";

    /// <summary>The extension of <paramref name="fileName"/>, lower case and without the dot; "" when none.</summary>
    public static string ExtensionOf(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return string.Empty;
        }

        var name = fileName.Trim();
        var dot = name.LastIndexOf('.');
        return dot < 0 || dot == name.Length - 1 ? string.Empty : name[(dot + 1)..].ToLowerInvariant();
    }
}
