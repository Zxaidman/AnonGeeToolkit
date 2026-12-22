using System.Reflection;
using AnonGee.App.Hosting;
using AnonGee.App.Ribbon;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Elements;
using AnonGee.Core.Settings;
using AnonGee.Features.Bulk;
using AnonGee.Features.Documentation;
using AnonGee.Features.Data;
using AnonGee.Features.Essentials;
using AnonGee.Features.Rebar;
using AnonGee.Features.Structural;
using AnonGee.Features.Filters;
using AnonGee.Features.Modeling;
using AnonGee.Features.Views;
using AnonGee.Features.Annotation;
using AnonGee.Features.ModelHealth;
using AnonGee.Revit.Hosting;
using AnonGee.Revit.Selection;
using AnonGee.Revit.Threading;
using AnonGee.UI.Appearance;
using AnonGee.UI.Progress;
using AnonGee.UI.Windows;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.App;

/// <summary>
/// AnonGee's entry point in Revit: builds the service container and the ribbon.
/// </summary>
/// <remarks>
/// Startup must never take Revit down: any failure is logged to
/// %LOCALAPPDATA%\AnonGee\logs and reported as a failed add-in, which Revit shows
/// in its own dialog.
/// </remarks>
public sealed class AnonGeeApplication : IExternalApplication
{
    private ServiceProvider? _services;
    private RibbonBuilder? _ribbon;

    /// <summary>The add-in version (semantic, from the git tag).</summary>
    public static string Version { get; } =
        typeof(AnonGeeApplication).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "unknown";

    /// <inheritdoc />
    public Result OnStartup(UIControlledApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        try
        {
            DependencyResolver.Install();
            UI.PackScheme.EnsureRegistered(); // Revit has no WPF Application to do it; see PackScheme.
            FileLog.Info($"AnonGee {Version} starting in Revit {application.ControlledApplication.VersionNumber}");

            _services = ConfigureServices(application).BuildServiceProvider(
                new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
            ServiceHost.Initialize(_services);
            SyncHostTheme(); // Before any window or pane shows.

            // Dockable panes can only be registered while Revit starts. Never throws;
            // a failure is reported when the user opens the pane.
            AnonGee.Features.Filters.FilterViewManager.FilterViewPane.Register(application, _services);

            // Excel bridge (HTTP routes + job folder). Never throws; disposed with the container.
            AnonGee.Features.Modeling.Bridge.BridgeStartup.Start(_services);

            _ribbon = new RibbonBuilder(application);
            _ribbon.Build(RibbonLayout.TabName, RibbonLayout.Panels);
            application.ThemeChanged += OnThemeChanged;

            return Result.Succeeded;
        }
#pragma warning disable CA1031 // Startup failures are logged and reported, never thrown into Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("AnonGee failed to start", ex);
            return Result.Failed;
        }
    }

    /// <inheritdoc />
    public Result OnShutdown(UIControlledApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        try
        {
            application.ThemeChanged -= OnThemeChanged;
            _services?.GetService<IWindowManager>()?.CloseAll();
            _services?.Dispose(); // Disposes the dispatcher's ExternalEvent.
            DependencyResolver.Uninstall();
            FileLog.Info("AnonGee stopped");
            return Result.Succeeded;
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("AnonGee failed to shut down cleanly", ex);
            return Result.Failed;
        }
    }

    private static ServiceCollection ConfigureServices(UIControlledApplication application)
    {
        var services = new ServiceCollection();

        // Platform. The dispatcher must be created here, in a valid API context.
        services.AddSingleton<IRevitDispatcher>(new RevitDispatcher());
        services.AddSingleton<IOwnerWindowProvider>(new RevitOwnerWindowProvider(application.MainWindowHandle));
        services.AddSingleton<IWindowManager, WindowManager>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IProgressService, ProgressService>();
        services.AddSingleton<ISettingsStore>(new JsonSettingsStore());
        services.AddSingleton<AppearanceService>();
        services.AddSingleton<ISelectionSource, RevitSelectionSource>();

        // Features, one line per feature project.
        services.AddEssentials();
        services.AddRebarTools();
        services.AddStructuralTools();
        services.AddFilterTools();
        services.AddModelingTools();
        services.AddBulkTools();
        services.AddDocumentationTools();
        services.AddData();
        services.AddViews();
        services.AddAnnotationTools();
        services.AddModelHealth();

        return services;
    }

    private void OnThemeChanged(object? sender, ThemeChangedEventArgs e)
    {
        SyncHostTheme();
        _ribbon?.ApplyIcons();
    }

    /// <summary>Tells the add-in whether Revit is dark; the user's setting decides what to do with it.</summary>
    private void SyncHostTheme()
    {
        if (_services?.GetService<AppearanceService>() is { } appearance)
        {
            appearance.HostIsDark = UIThemeManager.CurrentTheme == UITheme.Dark;
        }
    }
}
