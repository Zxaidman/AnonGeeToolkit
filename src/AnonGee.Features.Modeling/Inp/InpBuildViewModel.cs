using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Inp;
using AnonGee.Excel;
using AnonGee.Revit.Documents;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Modeling.Inp;

/// <summary>
/// The window behind BIM Generation and FramewinToBIM: read a PLANWIN / FRAMEWIN .inp file,
/// name its levels, pick the base types, and build the frame as one undo step.
/// </summary>
/// <remarks>
/// <para>One window for both, because they read the same file and build through the same path.
/// What differs is defaults (<see cref="InpBuildOptions.BimGeneration"/> and
/// <see cref="InpBuildOptions.Framewin"/>): type names, the slab thickness floor, whether
/// existing levels are renamed, whether slabs are joined, and that FramewinToBIM preselects the
/// concrete types it detects and writes a bill of quantities after the build.</para>
/// <para>The file is parsed and planned off Revit's thread; the model is reached only through
/// <see cref="IInpBuildService"/>, which checks it is still the model the window was opened on.</para>
/// </remarks>
public sealed partial class InpBuildViewModel : ObservableObject
{
    private readonly IInpBuildService _service;
    private readonly IDialogService _dialogs;
    private InpModelInfo? _model;
    private InpModel? _parsed;
    private string _parsedPath = string.Empty;

    /// <summary>Creates the view model for <paramref name="tool"/>.</summary>
    public InpBuildViewModel(InpTool tool, IInpBuildService service, IDialogService dialogs)
    {
        Tool = tool;
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        var naming = InpLevelNaming.Default;
        _prefix = naming.Prefix;
        _startName = naming.Start;
        _suffix = naming.Suffix;
        _separator = naming.Separator;
        UpdatePreview();
    }

    /// <summary>Which tool this is.</summary>
    public InpTool Tool { get; }

    /// <summary>The window title.</summary>
    public string Title => Tool == InpTool.Framewin ? "FramewinToBIM" : "BIM Generation";

    /// <summary>The header subtitle.</summary>
    public string Subtitle => Tool == InpTool.Framewin
        ? "FRAMEWIN .inp to a concrete frame, with a bill of quantities"
        : "PLANWIN / FRAMEWIN .inp to columns, beams and slabs";

    /// <summary>True for FramewinToBIM (shows the BOQ button).</summary>
    public bool IsFramewin => Tool == InpTool.Framewin;

    /// <summary>What the types card says about where the types came from.</summary>
    public string TypesHint => Tool == InpTool.Framewin
        ? "Picked automatically: the loaded type that is concrete. Change them if the pick is wrong; steel sections cannot be resized."
        : "Base types. Each section and thickness in the file gets its own duplicate of these.";

    /// <summary>Column types in the model.</summary>
    public IReadOnlyList<InpTypeChoice> ColumnTypes => _model?.Columns ?? [];

    /// <summary>Beam types in the model.</summary>
    public IReadOnlyList<InpTypeChoice> BeamTypes => _model?.Beams ?? [];

    /// <summary>Floor types in the model.</summary>
    public IReadOnlyList<InpTypeChoice> FloorTypes => _model?.Floors ?? [];

    /// <summary>The .inp file.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand))]
    private string _inputPath = string.Empty;

    /// <summary>Level naming: prefix ("00" counts up).</summary>
    [ObservableProperty]
    private string _prefix;

    /// <summary>Level naming: first ordinal ("0TH").</summary>
    [ObservableProperty]
    private string _startName;

    /// <summary>Level naming: suffix ("LVL.").</summary>
    [ObservableProperty]
    private string _suffix;

    /// <summary>Level naming: separator (" ").</summary>
    [ObservableProperty]
    private string _separator;

    /// <summary>The first three level names, as they will read.</summary>
    [ObservableProperty]
    private string _preview = string.Empty;

    /// <summary>Base column type.</summary>
    [ObservableProperty]
    private InpTypeChoice? _columnType;

    /// <summary>Base beam type.</summary>
    [ObservableProperty]
    private InpTypeChoice? _beamType;

    /// <summary>Base floor type.</summary>
    [ObservableProperty]
    private InpTypeChoice? _floorType;

    /// <summary>Pull each slab edge in by half the width of the beam nearest it.</summary>
    [ObservableProperty]
    private bool _insetSlabs = true;

    /// <summary>The side panel: the plan, then the result.</summary>
    [ObservableProperty]
    private string _report = "Pick an .inp file, then Read file.";

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Reading the model's types…");

    /// <summary>True while a call is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand), nameof(ReadCommand), nameof(ExportBoqCommand))]
    private bool _isBusy;

    partial void OnPrefixChanged(string value) => UpdatePreview();

    partial void OnStartNameChanged(string value) => UpdatePreview();

    partial void OnSuffixChanged(string value) => UpdatePreview();

    partial void OnSeparatorChanged(string value) => UpdatePreview();

    private InpLevelNaming Naming => new(Prefix ?? string.Empty, StartName ?? string.Empty, Suffix ?? string.Empty, Separator ?? string.Empty);

    private InpBuildOptions Options => Tool == InpTool.Framewin
        ? InpBuildOptions.Framewin(Naming) with { InsetSlabsToBeams = InsetSlabs }
        : InpBuildOptions.BimGeneration(Naming, InsetSlabs);

    /// <summary>Reads the model's types. Called when the window opens.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            _model = await _service.ReadModelAsync().ConfigureAwait(true);
            OnPropertyChanged(nameof(ColumnTypes));
            OnPropertyChanged(nameof(BeamTypes));
            OnPropertyChanged(nameof(FloorTypes));
            var useConcrete = Tool == InpTool.Framewin;
            ColumnType = (useConcrete ? Find(_model.Columns, _model.ConcreteColumn) : null) ?? First(_model.Columns);
            BeamType = (useConcrete ? Find(_model.Beams, _model.ConcreteBeam) : null) ?? First(_model.Beams);
            FloorType = (useConcrete ? Find(_model.Floors, _model.ConcreteFloor) : null) ?? First(_model.Floors);
            Status = Missing() is { Length: > 0 } missing
                ? StatusMessage.Error(missing)
                : StatusMessage.Info($"{_model.Title}: pick an .inp file.");
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Info($"{Title}: types not read: {ex.Message}");
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Picks the .inp file.</summary>
    [RelayCommand]
    private void Browse()
    {
        var path = _dialogs.OpenFile($"AnonGee · {Title} — select the input file", "Frame data (*.inp;*.txt)|*.inp;*.txt|All files (*.*)|*.*");
        if (path is not null)
        {
            InputPath = path;
        }
    }

    /// <summary>Parses the file and shows what would be built. Touches no model.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ReadAsync()
    {
        _parsed = null;
        await ParseAsync().ConfigureAwait(true);
    }

    /// <summary>Builds the plan, after a confirmation naming the counts. One undo step.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task GenerateAsync()
    {
        if (_model is null || ColumnType is null || BeamType is null)
        {
            Status = StatusMessage.Error(Missing() is { Length: > 0 } missing ? missing : "The model's types have not been read.");
            return;
        }

        if (!await ParseAsync().ConfigureAwait(true) || _parsed is null)
        {
            return;
        }

        var plan = InpPlan.From(_parsed, Options);
        var question = string.Create(CultureInfo.CurrentCulture, $"Build {plan.Columns.Count} column(s), {plan.Beams.Count} beam(s) and {plan.Slabs.Count} slab(s) on {plan.Levels.Count} level(s) in {_model.Title}?")
            + "\n\nElements built by an earlier run of this tool are updated, not duplicated. The whole run is one undo step.";
        if (!_dialogs.Confirm($"AnonGee · {Title}", question, "Generate"))
        {
            return;
        }

        IsBusy = true;
        try
        {
            Status = StatusMessage.Info("Building… Revit is busy until it finishes.");
            var result = await _service.BuildAsync(new InpBuildRequest(_model.Document, Tool, plan, Options, ColumnType.Id, BeamType.Id, FloorType?.Id)).ConfigureAwait(true);
            Report = Describe(result);
            Status = StatusMessage.Success($"Built: columns {result.Columns}; beams {result.Beams}; slabs {result.Slabs}.");
            if (Tool == InpTool.Framewin)
            {
                await ExportAsync(_model.Document).ConfigureAwait(true);
            }
        }
        catch (ModelChangedException ex)
        {
            Status = StatusMessage.Error(ex.Message);
            await LoadAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title} failed", ex);
            Status = StatusMessage.Error($"Nothing was built: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Writes the bill of quantities of what is in the model now. Read-only.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportBoqAsync()
    {
        if (_model is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await ExportAsync(_model.Document).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanRun() => !IsBusy && !string.IsNullOrWhiteSpace(InputPath);

    private bool CanExport() => !IsBusy && _model is not null;

    private async Task<bool> ParseAsync()
    {
        var path = InputPath.Trim().Trim('"');
        if (!File.Exists(path))
        {
            Status = StatusMessage.Error("Pick a valid .inp / .txt file.");
            return false;
        }

        try
        {
            if (_parsed is null || !string.Equals(_parsedPath, path, StringComparison.OrdinalIgnoreCase))
            {
                _parsed = await Task.Run(() => InpParser.ParseFile(path)).ConfigureAwait(true);
                _parsedPath = path;
            }
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Info($"{Title}: {path} not read: {ex.Message}");
            Status = StatusMessage.Error($"The file could not be read: {ex.Message}");
            return false;
        }

        if (_parsed.IsEmpty)
        {
            Status = StatusMessage.Error("No columns, beams or slabs were found in the file.");
            Report = "The file has no Columns, Beams or Slabs section with points in it.";
            return false;
        }

        Report = Describe(InpPlan.From(_parsed, Options));
        Status = StatusMessage.Info("Read. Nothing has been built yet; Generate builds it.");
        return true;
    }

    private async Task ExportAsync(DocumentKey document)
    {
        try
        {
            var items = await _service.TakeOffAsync(document).ConfigureAwait(true);
            if (items.Count == 0)
            {
                Status = StatusMessage.Info("BOQ export skipped: no structural elements found.");
                return;
            }

            var when = DateTime.Now;
            var source = string.IsNullOrEmpty(_parsedPath) ? InputPath : _parsedPath;
            var path = InpBoqWorkbook.PathFor(source, when);
            var sheets = InpBoqWorkbook.Build(items, source, when);
            await Task.Run(() => StyledWorkbookWriter.Write(path, sheets)).ConfigureAwait(true);
            Report += $"\n\nBOQ / material take-off\n  {path}";
            Status = StatusMessage.Success($"Bill of quantities written: {Path.GetFileName(path)}");
            if (_dialogs.Confirm($"AnonGee · {Title}", $"The bill of quantities is at\n{path}\n\nOpen it?", "Open"))
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            }
        }
        catch (ModelChangedException ex)
        {
            Status = StatusMessage.Error(ex.Message);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: BOQ export failed", ex);
            Status = StatusMessage.Error($"The bill of quantities was not written: {ex.Message}");
        }
    }

    private string Missing()
    {
        if (_model is null)
        {
            return string.Empty;
        }

        var needs = new List<string>();
        if (_model.Columns.Count == 0)
        {
            needs.Add("a structural column family");
        }

        if (_model.Beams.Count == 0)
        {
            needs.Add("a structural framing family");
        }

        if (Tool == InpTool.Framewin && _model.Columns.Count > 0 && _model.ConcreteColumn is null)
        {
            needs.Add("a concrete column family (for example Concrete-Rectangular-Column)");
        }

        if (Tool == InpTool.Framewin && _model.Beams.Count > 0 && _model.ConcreteBeam is null)
        {
            needs.Add("a concrete beam family (for example Concrete-Rectangular Beam)");
        }

        return needs.Count == 0 ? string.Empty : $"Load {string.Join(" and ", needs)} first.";
    }

    private string Describe(InpPlan plan)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"{Path.GetFileName(_parsedPath)}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  columns {plan.Columns.Count}, beams {plan.Beams.Count}, slabs {plan.Slabs.Count}");
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"Levels ({plan.Levels.Count})");
        foreach (var level in plan.Levels)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {level.ElevationMm,8} mm  {level.Name}");
        }

        var sections = plan.Columns.Select(c => c.TypeName).Concat(plan.Beams.Select(b => b.TypeName)).Distinct(StringComparer.Ordinal).Count();
        var thicknesses = plan.Slabs.Select(s => s.TypeName).Distinct(StringComparer.Ordinal).ToList();
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"Types: {sections} section(s); slabs {string.Join(", ", thicknesses)}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Base types: {ColumnType?.Label ?? "(none)"} / {BeamType?.Label ?? "(none)"} / {FloorType?.Label ?? "(none)"}");
        if (Tool == InpTool.Framewin && _model is { FloorIsConcrete: false, ConcreteFloor: not null })
        {
            text.AppendLine("  (the floor type was not detected as concrete)");
        }

        foreach (var note in plan.Notes)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {note}");
        }

        return text.ToString().TrimEnd();
    }

    private static string Describe(InpBuildResult result)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"LEVELS    created {result.LevelsCreated}, renamed {result.LevelsRenamed}");
        text.AppendLine(CultureInfo.InvariantCulture, $"COLUMNS   {result.Columns}");
        text.AppendLine(CultureInfo.InvariantCulture, $"BEAMS     {result.Beams}");
        text.AppendLine(CultureInfo.InvariantCulture, $"SLABS     {result.Slabs}");
        text.AppendLine(CultureInfo.InvariantCulture, $"JOINS     applied {result.Joined}, refused {result.JoinsFailed}");
        foreach (var note in result.Notes)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {note}");
        }

        if (result.Warnings.Count > 0)
        {
            text.AppendLine();
            text.AppendLine(CultureInfo.InvariantCulture, $"Revit warned ({result.Warnings.Count}):");
            foreach (var warning in result.Warnings.Take(20))
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  {warning}");
            }
        }

        return text.ToString().TrimEnd();
    }

    private void UpdatePreview()
    {
        var naming = Naming;
        Preview = string.Join("   ·   ", Enumerable.Range(0, 3).Select(naming.NameAt));
    }

    private static InpTypeChoice? First(IReadOnlyList<InpTypeChoice> choices) => choices.Count > 0 ? choices[0] : null;

    private static InpTypeChoice? Find(IReadOnlyList<InpTypeChoice> choices, InpTypeChoice? wanted) =>
        wanted is null ? null : choices.FirstOrDefault(c => c.Id == wanted.Id);
}
