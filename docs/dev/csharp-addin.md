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
  AnonGee.Core/              no Revit, no WPF: text rules, units, results, settings, logging,
                             and each tool's pure rules under <Domain>/ folders
  AnonGee.Excel/             .xlsx read/write (ClosedXML); no Revit, no WPF
  AnonGee.Revit/             dispatcher (ExternalEvent), document key, transactions,
                             selection, collectors, parameters, warning swallower, command base
  AnonGee.UI/                theme, ToolWindow + ToolFrame, dialogs, progress, check lists, icons
  AnonGee.Features.Essentials/   Essential panel: bulk tools, links, joins, columns, dims, schedules
  AnonGee.Features.Rebar/        Copy Rebar Visibility, Obscured Rebar, BBS Generator
  AnonGee.Features.Structural/   Round Element Distance, Draw Floor, Convert Floor,
                                 Convert Column (Shared/Swap is their common swap code), AutoLevel
  AnonGee.Features.Filters/      Filter View Manager
  AnonGee.Features.Modeling/     BIM Generation, FramewinToBIM, RC Automation, Excel bridge,
                                 Extract Template (one project: they share element builders)
  AnonGee.Features.Bulk/         Bulk Parameter Edit, Purge, Renumber, Duplicate, View Template
                                 Apply, Workset Assign, on the Bulk framework (Core/Revit/UI Bulk/)
  AnonGee.Features.Data/         Parameter Sync with Excel (rules in Core/ParameterSync)
  AnonGee.App/               IExternalApplication, DI container, ribbon, .addin manifest
tests/
  AnonGee.Core.Tests/        xUnit, runs on any OS
  AnonGee.Excel.Tests/       xUnit, runs on any OS
  AnonGee.Features.Essentials.Tests/   view models with a fake repository (Windows, no Revit)
  AnonGee.Features.Bulk.Tests/         Bulk tool view models with fake repositories (Windows, no Revit)
  AnonGee.Features.Data.Tests/         Parameter Sync view model with fakes (Windows, no Revit)
  AnonGee.UI.Tests/          opens every theme style and tool window offscreen (Windows, no Revit)
```

### Who may reference whom

| Project | May reference | Must not reference |
| --- | --- | --- |
| AnonGee.Core | nothing | Revit, WPF |
| AnonGee.Excel | Core | Revit, WPF |
| AnonGee.Revit | Core | WPF |
| AnonGee.UI | Core | Revit |
| AnonGee.Features.* | Core, Excel, Revit, UI | other Features |
| AnonGee.App | everything | |

## Build

Requires the .NET 10 SDK. Revit is not needed to build: the API comes from the
`Nice3point.Revit.Api.*` reference packages.

```bash
dotnet build AnonGee.sln -c Release -p:RevitVersion=2025   # net8.0-windows
dotnet build AnonGee.sln -c Release -p:RevitVersion=2026   # net8.0-windows (default)
dotnet build AnonGee.sln -c Release -p:RevitVersion=2027   # net10.0-windows
dotnet test tests/AnonGee.Core.Tests                       # any OS
dotnet test AnonGee.sln -p:RevitVersion=2026                # Windows: adds view-model and window tests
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

One semantic version, `MAJOR.MINOR.PATCH`, for the whole add-in, read from the git tag by
MinVer and chosen at merge by the PR's `release:*` label
([release pipeline](release-pipeline.md)). Judge a change by what it does to the person
using the add-in or to code built on it, not by the size of the diff:

| Bump | When | Examples |
| --- | --- | --- |
| **Major** | Something the user made or set up stops working, or a job the add-in did is gone with no replacement. | A Revit version dropped; saved settings, rule files or workbooks no longer read; a public API or bridge route changed incompatibly; an install step the user must redo. |
| **Minor** | The add-in can do something new, or a tool changes, while everything made before still works. | A new tool or option; tools merged, moved, renamed or retired when another tool does their job; a ribbon or design change; a new Revit version. |
| **Patch** | Fixes only: nothing new to learn. | A bug fix, wording, speed. |

- Pre-releases from `dev` read `<version>-alpha.N`; `main` publishes the stable version.
- Name what changed for users in `CHANGELOG.md` under the coming version: **Changed**,
  **Added**, **Fixed**, **Removed** (say what replaces a removed tool).
- Versioned contracts inside the add-in (theme tokens, workbook format, rule files) use the
  same rule from the point of view of their readers.
- The pyRevit extension's 2.x rule (a removed tool was major) no longer applies.

## Code standard

Every change should leave the code **minimal, simple, modular and API-ready**, and improve
user, developer and agent experience together without breaking anything.

- **Minimal:** the least code that does the job. Delete dead code, duplicate tools and
  unused options in the same PR; never keep two ways to do one task.
- **Simple:** plain names, one obvious path, no cleverness. If a window needs helper text
  to make sense, fix the layout instead.
- **Modular:** pure rules in `AnonGee.Core` (tested anywhere), Revit access in
  `AnonGee.Revit` behind interfaces, windows in `AnonGee.UI` / features. One tool, one
  folder; shared code lives once (see *Shared building blocks*).
- **API-ready when needed:** keep inputs and results plain records with no Revit or WPF
  types, so a rule can be called from a test, the bridge or a future API without change.
  Add the API itself only when something needs it.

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

## Shared building blocks (use these; do not re-write them in a tool)

| Need | Use | Project |
| --- | --- | --- |
| Message, yes/no, warning | `IDialogService.Alert / Confirm / ConfirmWarning` | UI |
| Pick from a list (pyRevit `SelectFromList`) | `IDialogService.Pick(new PickListRequest<T>(...))` | UI |
| A few big choices (pyRevit `CommandSwitchWindow`) | `IDialogService.Choose` | UI |
| Result summary with failures and Copy | build a `RunReport`, then `IDialogService.ShowReport` | Core + UI |
| Open / save file, pick folder | `IDialogService.OpenFile / SaveFile / PickFolder` | UI |
| Progress bar with Cancel (pyRevit `ProgressBar`) | `IProgressService.Run(title, scope => ...)` | UI |
| Searchable tick list inside a window | `CheckList<T>` + `<ctl:CheckListBox/>` | UI |
| Window chrome (header, accent, status, footer) | derive from `ToolWindow`, wrap content in `<ctl:ToolFrame>` | UI |
| Selection or pick (pyRevit `get_selection`/`pick_elements`) | `uiDoc.SelectedOrPick(predicate, prompt)` | Revit |
| Typed queries | `doc.InstancesOf<T>()`, `doc.InstancesOf(category, view)`, `doc.TypesOf<T>(category)`, `doc.LevelsByElevation()` | Revit |
| Parameter text get/set | `param.DisplayValue()`, `param.TrySetFromText(text)`, `elem.LookupOnInstanceOrType(name)` | Revit |
| Category tests | `elem.IsCategory(...)`, `elem.CategoryName()`, `CategoryExtensions.Columns` | Revit |
| Transaction (one Ctrl+Z) | `doc.Change(name, ...)` | Revit |
| Batch transaction without warning pop-ups (pyRevit `swallow_errors`) | `doc.ChangeQuietly(name, ..., out warnings)` | Revit |
| mm / ft / degrees, parse "1200 mm" | `Length`, `Angle` | Core |
| "Level 2" before "Level 10" | `NaturalComparer.Instance` | Core |
| Cluster by coordinate with tolerance | `Grouping.ClusterBy` | Core |
| Remember last inputs (pyRevit `script.get_config`) | `ISettingsStore.Load<T>(key) / Save` | Core |
| Excel export / import | `WorkbookWriter.Write(path, SheetTable...)`, `WorkbookReader` | Excel |
| Log | `FileLog.Info / Error` (%LOCALAPPDATA%\AnonGee\logs) | Core |

When two tools need the same logic, it goes into the lowest project both can see
(Core first), never copied. A helper used by one tool stays in that tool's folder.

## Theme contract (how a new design system is applied)

Every window derives from `AnonGee.UI.Windows.ToolWindow` and wraps its content in
`AnonGee.UI.Controls.ToolFrame`. Tool XAML may use only:

- the frame (`Header`, `Subtitle`, `Accent` = Primary / Danger / Neutral, `Status`, `IsBusy`, `Footer`);
- the named styles in `Themes/Controls.xaml` and `Themes/Typography.xaml`
  (`ButtonPrimary`, `ButtonSecondary`, `ButtonGhost`, `ButtonDanger`, `InputTextBox`,
  `InputComboBox`, `InputCheckBox`, `InputListBox`, `TextH3`, `TextBody`, `TextCaption`, ...);
- the shared controls (`CheckListBox`, `StatusBadge`) and converters;
- plain `DataGrid`, `TabControl` and `ProgressBar`: they are styled implicitly by
  `Themes/Data.xaml`, so tool XAML names no style for them.

No colours, fonts or header layouts in tool XAML. A new design system replaces the
dictionaries in `src/AnonGee.UI/Themes/` (keeping the keys), `Data.xaml` and `Frame.xaml`, and
every tool window follows without being edited.

**Standing UI rules** (readable Segoe UI text, no system colours, Revit-like dark palette,
themed title bar instead of the Windows one, collapsible cards and tags, no scrolling at the
default size) are listed in `src/AnonGee.UI/Themes/README.md`. Read them before adding a window.

**Merging theme files.** Each theme file merges the parts it uses with
`<themes:ThemePart Part="Controls"/>`, never with `Source=` on a sibling. Inside Revit there
is no WPF `Application`, and a dictionary loaded by `Source` cannot see its siblings, so a
`StaticResource` that relied on a sibling resolved to `UnsetValue` and every window failed to
open (fixed in 3.0.0-alpha.3). `tests/test_theme_palette.py` checks each file's references
statically on any OS; `tests/AnonGee.UI.Tests` loads every style and window on Windows CI.

## Porting a tool: checklist

1. Read the pyRevit tool (`script.py`, `bundle.yaml`, any shared lib) and its tests.
2. Put pure rules in `AnonGee.Core` with xUnit tests (Linux-runnable). Example:
   `NameReplacer`, `RenameRules` and `RenamePlan` for Bulk Rename (the preview and the rename share them).
3. Put model access behind an interface in the feature project
   (`IBulkTargetRepository`) with a Revit implementation that only uses the dispatcher.
4. Write the view model with CommunityToolkit.Mvvm and the window in XAML using the
   shared theme (derive from `ToolWindow`; anything else merges `<themes:ThemePart Part="Theme"/>`)
   and `StatusBadge`.
5. **Icons:** copy the tool's `icon.png` (and `icon.dark.png`) to
   `assets/brand/icons/<ToolKey>/`, then run
   `python tools/icons/make_ribbon_icons.py src/<FeatureProject> <ToolKey>`.
   Ribbon buttons get 16 px and 32 px; the dark variant is used when Revit's theme
   is dark.
6. **Ribbon:** define the button in the feature's fragment file
   `src/AnonGee.App/Ribbon/Features/<Feature>Ribbon.cs` (tooltip and long description
   from `bundle.yaml`), and place it in `RibbonLayout.cs`. The tab's panels run in work
   order: **Model** (Auto Level, BIM Generation split), **Structure** (Floors and Rebar
   Visibility splits; Rotate Column, Round Element Distance, Joins pulldown), **Views**
   (Link Manager), **Document** (Tag and
   Annotate, Export Schedule, the Bulk pulldown with Rename, Delete and the other Bulk tools) and **Labs** (tools
   still in development: Filter View Manager, RC Automation, BBS Generator, Extract Template,
   Excel Bridge pulldown, Section and Callout Box, and the rest). One task, one tool: before
   adding a button, check no other tool already does the job. A new
   tool starts in Labs and moves to its discipline panel once it is checked in Revit.
7. Add a thin command class (`[Transaction(TransactionMode.Manual)]`, derived from
   `AnonGeeCommand`) and register services in the feature's `Add...()` method.
8. Build for 2025, 2026 and 2027; test in Revit.
9. **Port and remove:** once it works in Revit, delete the pyRevit pushbutton (and
   any Python module nothing else uses) in the same pull request.
10. Add the tool to the 3.x section of `CHANGELOG.md`.

## Ported so far

| pyRevit button | C# command | Release |
| --- | --- | --- |
| Essential › Modify › ToggleLinked | `LinkManagerCommand` (Toggle Links merged into Link Manager in 3.1.0) | 3.0.0-alpha.1 |
| Views › Link Manager (Revit + CAD links: reload, reload from, unload, pin, visibility) | `LinkManagerCommand` | 3.0.0 |
| Document › Bulk › Delete (one window, 14 element types, where-used preview) | `BulkDeleteCommand` | 3.0.0-alpha.3 |
| Document › Bulk › Rename (one window, 15 element types, rule cards, live preview) | `BulkRenameCommand` | 3.0.0-alpha.3 |
| Essential › Action › Rotate Column, AutoDIM, Export Schedule | `RotateColumnCommand` (a window since 3.1.0), `ExportScheduleCommand`; AutoDIM became Tag and Annotate's Dimension tab in 3.1.0 | 3.0.0-alpha.2 |
| Essential › Modify › JoinPriority, UnjoinByCategory | `JoinPriorityCommand`, `UnjoinByCategoryCommand` | 3.0.0-alpha.2 |
| Essential › Rebar › Copy Rebar Visibility, Obscured Rebar | `CopyRebarVisibilityCommand`, `ObscuredRebarCommand` | 3.0.0-alpha.2 |
| Essential › StrucBIM › Convert Floor, Draw Floor, Round Element Distance | `ConvertFloorCommand`, `DrawFloorCommand`, `RoundElementDistCommand` | 3.0.0-alpha.2 |
| Essential › AutoLevel (now also DWG) | `AutoLevelCommand` | 3.0.0-alpha.2 |
| Advance › One / Multi Filter Parameter, Parameter Combine | `ParameterEditCommand` (Document › Bulk › Parameter Edit; the three merged into it in 3.1.0) | 3.0.0-alpha.2 |
| Dev › Filter View Manager (+ dockable rule pane) | `FilterViewManagerCommand` | 3.0.0-alpha.2 |
| Dev › BBS Generator, Extract Template, RC Automation | `BbsGeneratorCommand`, `ExtractTemplateCommand`, `RcAutomationCommand` | 3.0.0-alpha.2 |
| Core › BIM Generation, FramewinToBIM (one shared INP parser and builder) | `BimGenerationCommand`, `FramewinToBimCommand` | 3.0.0-alpha.2 |
| Dev › Bridge Check, Bridge Listener (add-in serves the same /anongee routes) | `BridgeCheckCommand`, `BridgeListenerCommand` | 3.0.0-alpha.2 |
| New › Labs › Section and Callout Box (no pyRevit predecessor) | `SectionBoxCommand` | unreleased |
| New › Labs › Convert Column (no pyRevit predecessor) | `ConvertColumnCommand` | 3.3.0 (unreleased) |
