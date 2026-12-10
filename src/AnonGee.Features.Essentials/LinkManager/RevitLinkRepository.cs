using AnonGee.Core.Diagnostics;
using AnonGee.Core.Links;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Links;
using AnonGee.Revit.Threading;
using AnonGee.Revit.Views;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Essentials.LinkManager;

/// <summary>Revit implementation of <see cref="ILinkRepository"/>.</summary>
/// <remarks>
/// <para>
/// Every call goes through the dispatcher, so it is safe from the modeless window. Pin, hide
/// and CAD reloads are each one named transaction (one Ctrl+Z). Revit link loading and
/// unloading cannot be in a transaction and clears Revit's Undo history; the view model warns
/// the user before asking for it.
/// </para>
/// </remarks>
public sealed class RevitLinkRepository : ILinkRepository
{
    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitLinkRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<LinkSnapshot> LoadAsync() =>
        _revit.RunAsync(app =>
        {
            var document = app.RequireActiveDocument();
            var view = document.ActiveView;
            return new LinkSnapshot(
                DocumentKey.Of(document),
                document.IsWorkshared,
                view?.Name ?? string.Empty,
                LinksCategory.StateOf(view),
                LinkScanner.Scan(document, view));
        });

    /// <inheritdoc />
    public Task<LinkBatchResult> RunAsync(LinkAction action, DocumentKey document, IReadOnlyCollection<long> typeIds)
    {
        ArgumentNullException.ThrowIfNull(typeIds);
        if (action == LinkAction.ReloadFrom)
        {
            throw new ArgumentException("Use ReloadFromAsync to load a link from a new file.", nameof(action));
        }

        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var batch = new LinkBatchBuilder();
            var ready = Ready(doc, action, typeIds, batch);
            switch (action)
            {
                case LinkAction.Reload:
                    ReloadCad(doc, ready.Where(l => l.Kind == LinkKind.Cad), batch);
                    ForEachRevitLink(doc, ready, batch, LinkLoader.Reload);
                    break;
                case LinkAction.Unload:
                    ForEachRevitLink(doc, ready, batch, type => LinkLoader.Unload(type, forMeOnly: false));
                    break;
                case LinkAction.UnloadForMe:
                    ForEachRevitLink(doc, ready, batch, type => LinkLoader.Unload(type, forMeOnly: true));
                    break;
                case LinkAction.Pin:
                case LinkAction.Unpin:
                    SetPinned(doc, ready, action == LinkAction.Pin, batch);
                    break;
                case LinkAction.Hide:
                case LinkAction.Show:
                    SetHiddenInView(doc, ready, action == LinkAction.Hide, batch);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(action), action, null);
            }

            return batch.Build();
        });
    }

    /// <inheritdoc />
    public Task<LinkBatchResult> ReloadFromAsync(DocumentKey document, long typeId, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var batch = new LinkBatchBuilder();
            var link = Ready(doc, LinkAction.ReloadFrom, [typeId], batch).SingleOrDefault();
            if (link is null)
            {
                return batch.Build();
            }

            var reason = doc.GetElement(new ElementId(typeId)) switch
            {
                RevitLinkType type => LinkLoader.ReloadFrom(type, path),
                CADLinkType type => doc.Change("AnonGee · Reload CAD Link From", () => LinkLoader.ReloadFrom(type, path)),
                _ => "no longer in the model",
            };
            Record(batch, link.Name, reason);
            return batch.Build();
        });
    }

    /// <inheritdoc />
    public Task SetLinksCategoryHiddenAsync(DocumentKey document, bool hidden, ViewTemplateFix fix) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            LinksCategory.SetHidden(doc, doc.ActiveView, hidden, fix);
        });

    /// <summary>
    /// The ticked links that <paramref name="action"/> applies to now; the rest are recorded as
    /// skipped. Rules are checked against a fresh scan, not the window's possibly stale list.
    /// </summary>
    private static List<LinkInfo> Ready(Document doc, LinkAction action, IReadOnlyCollection<long> typeIds, LinkBatchBuilder batch)
    {
        var wanted = typeIds.ToHashSet();
        var ready = new List<LinkInfo>();
        foreach (var link in LinkScanner.Scan(doc, doc.ActiveView).Where(l => wanted.Remove(l.TypeId)))
        {
            var reason = LinkRules.WhyNot(action, link, doc.IsWorkshared);
            if (reason is null)
            {
                ready.Add(link);
            }
            else
            {
                batch.Skip(link.Name, reason);
            }
        }

        foreach (var missing in wanted)
        {
            batch.Skip($"#{missing}", "no longer in the model");
        }

        return ready;
    }

    private static void ForEachRevitLink(Document doc, IEnumerable<LinkInfo> links, LinkBatchBuilder batch, Func<RevitLinkType, string?> operation)
    {
        foreach (var link in links.Where(l => l.Kind == LinkKind.Revit))
        {
            var reason = doc.GetElement(new ElementId(link.TypeId)) is RevitLinkType type
                ? operation(type)
                : "no longer in the model";
            Record(batch, link.Name, reason);
        }
    }

    private static void ReloadCad(Document doc, IEnumerable<LinkInfo> links, LinkBatchBuilder batch)
    {
        var list = links.ToList();
        if (list.Count == 0)
        {
            return;
        }

        var outcomes = doc.Change("AnonGee · Reload CAD Links", () => list
            .Select(link => (Name: link.Name, Reason: doc.GetElement(new ElementId(link.TypeId)) is CADLinkType type
                ? LinkLoader.Reload(type)
                : "no longer in the model"))
            .ToList());
        foreach (var (name, reason) in outcomes)
        {
            Record(batch, name, reason);
        }
    }

    private static void SetPinned(Document doc, List<LinkInfo> links, bool pinned, LinkBatchBuilder batch)
    {
        if (links.Count == 0)
        {
            return;
        }

        doc.Change(pinned ? "AnonGee · Pin Links" : "AnonGee · Unpin Links", () =>
        {
            foreach (var link in links)
            {
                Record(batch, link.Name, Try(() =>
                {
                    foreach (var element in Instances(doc, link).Where(e => e.Pinned != pinned))
                    {
                        element.Pinned = pinned;
                    }
                }));
            }
        });
    }

    private static void SetHiddenInView(Document doc, List<LinkInfo> links, bool hide, LinkBatchBuilder batch)
    {
        var view = doc.ActiveView;
        if (links.Count == 0 || view is null)
        {
            return;
        }

        doc.Change(hide ? "AnonGee · Hide Links in View" : "AnonGee · Show Links in View", () =>
        {
            foreach (var link in links)
            {
                Record(batch, link.Name, Try(() =>
                {
                    var ids = Instances(doc, link)
                        .Where(e => e.CanBeHidden(view) && e.IsHidden(view) != hide)
                        .Select(e => e.Id)
                        .ToList();
                    if (ids.Count == 0)
                    {
                        return;
                    }

                    if (hide)
                    {
                        view.HideElements(ids);
                    }
                    else
                    {
                        view.UnhideElements(ids);
                    }
                }));
            }
        });
    }

    private static IEnumerable<Element> Instances(Document doc, LinkInfo link) =>
        link.InstanceIds.Select(id => doc.GetElement(new ElementId(id))).OfType<Element>();

    private static string? Try(Action change)
    {
        try
        {
            change();
            return null;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            return ex.Message.TrimEnd('.');
        }
    }

    private static void Record(LinkBatchBuilder batch, string name, string? reason)
    {
        if (reason is null)
        {
            batch.Done();
        }
        else
        {
            FileLog.Info($"Link Manager: {name} skipped: {reason}");
            batch.Skip(name, reason);
        }
    }
}
