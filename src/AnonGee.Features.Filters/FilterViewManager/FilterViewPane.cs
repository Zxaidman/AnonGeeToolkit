using AnonGee.Core.Diagnostics;
using AnonGee.Core.Filters;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>
/// The "AnonGee Filter Views" dockable pane. Revit accepts a pane only while the add-in starts,
/// so <see cref="Register"/> must be called from <c>OnStartup</c>; the Panel button then shows it.
/// </summary>
public sealed class FilterViewPane : IDockablePaneProvider
{
    /// <summary>The pane's id: the same GUID the pyRevit pane used, so Revit's saved dock position carries over.</summary>
    public static readonly Guid PaneGuid = new("7B3A9C14-5E62-4D18-9F07-2A6C8D3B1E45");

    /// <summary>The pane's title.</summary>
    public const string Title = "AnonGee Filter Views";

    private readonly FilterViewPanePage _page;

    private FilterViewPane(FilterViewPanePage page) => _page = page;

    /// <summary>The pane's id for <c>UIApplication.GetDockablePane</c>.</summary>
    public static DockablePaneId PaneId => new(PaneGuid);

    /// <summary>Whether <see cref="Register"/> succeeded this session.</summary>
    public static bool IsRegistered { get; private set; }

    /// <summary>Why registration failed, or that it was never attempted.</summary>
    public static string RegistrationProblem { get; private set; } = "the add-in did not register it at Revit start";

    /// <summary>
    /// Registers the pane, hidden until the Panel button shows it. Call once from
    /// <c>OnStartup</c>, after the service provider is built. Never throws: a failure is
    /// logged and the Panel button says why.
    /// </summary>
    public static void Register(UIControlledApplication application, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(application);
        ArgumentNullException.ThrowIfNull(services);
        if (IsRegistered)
        {
            return;
        }

        try
        {
            var page = new FilterViewPanePage(new FilterViewPaneViewModel(
                services.GetRequiredService<IFilterViewRepository>(),
                services.GetRequiredService<FilterRuleStore>(),
                services.GetRequiredService<FilterViewLog>()));
            application.RegisterDockablePane(PaneId, Title, new FilterViewPane(page));
            IsRegistered = true;
            RegistrationProblem = string.Empty;
        }
#pragma warning disable CA1031 // Startup must go on without the pane; the Panel button reports why.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            RegistrationProblem = $"RegisterDockablePane refused: {ex.Message}";
            FileLog.Error("Filter Views pane not registered", ex);
        }
    }

    /// <inheritdoc/>
    public void SetupDockablePane(DockablePaneProviderData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.FrameworkElement = _page;
        data.InitialState = new DockablePaneState { DockPosition = DockPosition.Top };
        data.VisibleByDefault = false;
    }
}
