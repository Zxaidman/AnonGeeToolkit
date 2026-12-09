# The C# add-in (AnonGee 3.x)

AnonGee is moving from a pyRevit extension (2.x) to a C# Revit add-in with
modeless WPF windows (3.x). Both live in this repository until the last tool is
ported; then `AnonGee.extension/` is deleted and 3.0.0 ships.

- Migration plan: https://claude.ai/artifact/BMPi9j23ZzKgUWDsUM7B5L
- Folder architecture: https://claude.ai/artifact/DUY4F7qtnztDMNkW21pudg

## Layout

```text
AnonGee.sln
Directory.Build.props        Revit year switch, version (MinVer), analyzers
Directory.Packages.props     every NuGet version, in one place
global.json                  .NET 10 SDK (builds the net8 and net10 targets)
assets/brand/icons/          96 px icon masters, one folder per tool key
tools/icons/                 make_ribbon_icons.py: masters -> 16/32 px ribbon icons
src/
  AnonGee.Core/              no Revit, no WPF: text rules, results, logging
  AnonGee.Revit/             dispatcher (ExternalEvent), document key, transactions, command base
  AnonGee.UI/                theme, window manager, dialogs, status badge, icon loader
  AnonGee.Features.Essentials/   Essential panel tools, each with its icons
  AnonGee.App/               IExternalApplication, DI container, ribbon, .addin manifest
tests/
  AnonGee.Core.Tests/        xUnit, runs on any OS
  AnonGee.Features.Essentials.Tests/   view models with a fake repository (Windows, no Revit)
```

### Who may reference whom

| Project | May reference | Must not reference |
| --- | --- | --- |
| AnonGee.Core | nothing | Revit, WPF |
| AnonGee.Revit | Core | WPF |
| AnonGee.UI | Core | Revit |
| AnonGee.Features.* | Core, Revit, UI | other Features |
| AnonGee.App | everything | |

## Build

Requires the .NET 10 SDK. Revit is not needed to build: the API comes from the
`Nice3point.Revit.Api.*` reference packages.

```bash
dotnet build AnonGee.sln -c Release -p:RevitVersion=2025   # net8.0-windows
dotnet build AnonGee.sln -c Release -p:RevitVersion=2026   # net8.0-windows (default)
dotnet build AnonGee.sln -c Release -p:RevitVersion=2027   # net10.0-windows
dotnet test tests/AnonGee.Core.Tests                       # any OS
dotnet test AnonGee.sln -p:RevitVersion=2026                # Windows: adds the view-model tests
```

Each build stages a ready-to-copy add-in in
`bin/AnonGee.App/R<year>/<config>/<tfm>/deploy/`:

```text
AnonGee.addin
AnonGee/AnonGee.App.dll ...
```

**Try it in Revit (Windows):** a `Debug` build copies that folder into
`%APPDATA%\Autodesk\Revit\Addins\<year>\` automatically. Close Revit, build, start
Revit, and look for the **AnonGee Beta** tab. The first start asks whether to load
the unsigned add-in; choose *Always Load*. Logs are in `%LOCALAPPDATA%\AnonGee\logs`.

## Versioning

One semantic version for the whole add-in, read from the git tag by MinVer:

| Tag | Version | Meaning |
| --- | --- | --- |
| none | 3.0.0-alpha.0.N | untagged development build |
| v3.0.0-alpha.1 | 3.0.0-alpha.1 | first tools ported (this release) |
| v3.0.0-beta.1 | 3.0.0-beta.1 | every tool ported |
| v3.0.0 | 3.0.0 | pyRevit extension deleted |

The pyRevit extension keeps its own 2.x line (fixes only) until then.

## Modeless windows: the rules

1. **Only the dispatcher touches the model.** A window's view model calls
   `await dispatcher.RunAsync(app => ...)`; Revit runs it inside one shared
   `ExternalEvent`, in order, and the result or exception comes back to the caller.
2. **No Revit objects in view models.** Return ids, names and records
   (`NamedItem`, `BulkSnapshot`). An `Element` kept in a view model is invalid as
   soon as the user changes anything.
3. **Check the model before writing.** A window stays open while the user switches
   models. Keep the `DocumentKey` you loaded from and pass it back; the write throws
   `ModelChangedException` if the active model is different, and the window reloads.
4. **One named transaction per user action** (`document.Change("AnonGee · ...", ...)`),
   so one Ctrl+Z undoes it.
5. **One window per tool**: `IWindowManager.ShowSingle` brings an open window to the
   front instead of opening a second one. Windows are owned by Revit's main window
   and run on Revit's UI thread; there is no second UI thread.
6. **Commands stay thin.** A ribbon command opens a window or runs one short
   transaction. Logic lives in services (testable behind interfaces) and Core
   (testable anywhere).

### Hosting web content later

`AnonGee.UI` is plain WPF, so a WebView2 control (HTML/CSS/three.js) can be placed
in any window or dockable pane later without changing this structure. Revit ships
its own WebView2 runtime and loader; when that work starts, match Revit's
`Microsoft.Web.WebView2` version rather than bundling a different one.

## Porting a tool: checklist

1. Read the pyRevit tool (`script.py`, `bundle.yaml`, any shared lib) and its tests.
2. Put pure rules in `AnonGee.Core` with xUnit tests (Linux-runnable). Example:
   `NameReplacer` and `RenamePlan` for Bulk Rename.
3. Put model access behind an interface in the feature project
   (`IBulkTargetRepository`) with a Revit implementation that only uses the dispatcher.
4. Write the view model with CommunityToolkit.Mvvm and the window in XAML using the
   shared theme (`pack://application:,,,/AnonGee.UI;component/Themes/Theme.xaml`)
   and `StatusBadge`.
5. **Icons:** copy the tool's `icon.png` (and `icon.dark.png`) to
   `assets/brand/icons/<ToolKey>/`, then run
   `python tools/icons/make_ribbon_icons.py src/<FeatureProject> <ToolKey>`.
   Ribbon buttons get 16 px and 32 px; the dark variant is used when Revit's theme
   is dark.
6. **Ribbon:** add the button to `src/AnonGee.App/Ribbon/RibbonLayout.cs` in the
   same panel and stack as the pyRevit tab, with the tooltip and long description
   from `bundle.yaml`.
7. Add a thin command class (`[Transaction(TransactionMode.Manual)]`, derived from
   `AnonGeeCommand`) and register services in the feature's `Add...()` method.
8. Build for 2025, 2026 and 2027; test in Revit.
9. **Port and remove:** once it works in Revit, delete the pyRevit pushbutton (and
   any Python module nothing else uses) in the same pull request.
10. Add the tool to the 3.x section of `CHANGELOG.md`.

## Ported so far

| pyRevit button | C# command | Release |
| --- | --- | --- |
| Essential › Modify › ToggleLinked | `ToggleRevitLinksCommand` | 3.0.0-alpha.1 |
| Essential › Bulk Tool › Bulk Delete (3 buttons) | `BulkDelete*Command` | 3.0.0-alpha.1 |
| Essential › Bulk Tool › Bulk Rename (3 buttons) | `BulkRename*Command` | 3.0.0-alpha.1 |
