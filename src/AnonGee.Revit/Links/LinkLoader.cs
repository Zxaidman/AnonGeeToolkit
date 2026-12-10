using Autodesk.Revit.DB;

namespace AnonGee.Revit.Links;

/// <summary>
/// Loads, reloads and unloads one link, following the Revit API's transaction rules.
/// </summary>
/// <remarks>
/// <para>Shared helper (owner: Link Manager).</para>
/// <para>
/// <b>Revit links</b> (<see cref="RevitLinkType"/>): Revit refuses these calls while any
/// transaction, group or sub-transaction is open, regenerates the model, and clears the Undo
/// history. Call them with nothing open, and warn the user first.
/// </para>
/// <para>
/// <b>CAD links</b> (<see cref="CADLinkType"/>) change the model like any edit: call them inside
/// a transaction; they stay undoable. The API cannot unload a CAD link, and can only reload a
/// DWG from a new path.
/// </para>
/// Each method returns null on success or a short reason on failure; Revit's own refusals
/// (<see cref="Autodesk.Revit.Exceptions.ApplicationException"/>) become reasons, so one bad
/// link never stops a batch.
/// </remarks>
public static class LinkLoader
{
    /// <summary>Reloads a Revit link, or restores one unloaded for this user only. No transaction may be open.</summary>
    public static string? Reload(RevitLinkType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Guard(type.Document, () =>
        {
            if (type.LocallyUnloaded)
            {
                var status = type.RevertLocalUnloadStatus();
                return status == LinkedFileStatus.Loaded ? null : $"still {status}";
            }

            return Reason(type.Reload());
        });
    }

    /// <summary>Loads a Revit link from <paramref name="path"/> (absolute). No transaction may be open.</summary>
    public static string? ReloadFrom(RevitLinkType type, string path)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Guard(type.Document, () =>
            Reason(type.LoadFrom(ModelPathUtils.ConvertUserVisiblePathToModelPath(path), null))); // null: keep the link's worksets.
    }

    /// <summary>
    /// Unloads a Revit link for everyone, or for this user only when <paramref name="forMeOnly"/>.
    /// Unsaved shared-coordinate changes in the link are discarded. No transaction may be open.
    /// </summary>
    public static string? Unload(RevitLinkType type, bool forMeOnly)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Guard(type.Document, () =>
        {
            if (forMeOnly)
            {
                return type.UnloadLocally(null) ? null : "Revit did not unload it";
            }

            type.Unload(null);
            return null;
        });
    }

    /// <summary>Reloads a CAD link from its saved path. Call inside a transaction.</summary>
    public static string? Reload(CADLinkType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Guard(null, () => Reason(type.Reload()));
    }

    /// <summary>Loads a DWG link from <paramref name="path"/> (absolute). Call inside a transaction.</summary>
    public static string? ReloadFrom(CADLinkType type, string path)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Guard(null, () => Reason(type.LoadFrom(path)));
    }

    private static string? Guard(Document? mustBeIdle, Func<string?> work)
    {
        if (mustBeIdle is { IsModifiable: true })
        {
            // A programming error, not a user one: callers must close their transaction first.
            throw new InvalidOperationException("Revit links can only be loaded or unloaded with no transaction open.");
        }

        try
        {
            return work();
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            return ex.Message.TrimEnd('.');
        }
    }

    private static string? Reason(LinkLoadResult? result)
    {
        if (result is null)
        {
            return "Revit returned no result";
        }

        return LinkLoadResult.IsCodeSuccess(result.LoadResult) ? null : result.LoadResult switch
        {
            LinkLoadResultType.LinkNotFound => "file not found",
            LinkLoadResultType.LinkNotOpenable => "file could not be opened",
            LinkLoadResultType.SameModelAsHost or LinkLoadResultType.SameCentralModelAsHost => "it is this model",
            LinkLoadResultType.LinkOpenAsHost => "the file is open in this session",
            LinkLoadResultType.ExternalServerMissing => "the server is not available",
            LinkLoadResultType.LinkExists => "another link already uses that file",
            _ => result.LoadResult.ToString(),
        };
    }
}
