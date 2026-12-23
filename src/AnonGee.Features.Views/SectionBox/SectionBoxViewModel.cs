using System.Collections.ObjectModel;
using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Geometry3D;
using AnonGee.Core.SectionBoxes;
using AnonGee.Core.Settings;
using AnonGee.Core.Text;
using AnonGee.Core.Units;
using AnonGee.Revit.Documents;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Views.SectionBox;

/// <summary>One row of the preview: a view Create will make.</summary>
/// <param name="Name">View name.</param>
/// <param name="Size">"4 200 × 3 000 × 2 700 mm".</param>
/// <param name="Turn">"0°" or the box's rotation.</param>
public sealed record BoxPreviewRow(string Name, string Size, string Turn);

/// <summary>
/// Section and Callout Box: fit a 3D section box, a section or a callout around the selection
/// or around rooms, with an offset, and preview every view before it is made.
/// </summary>
/// <remarks>
/// All fitting and naming is <see cref="SectionBoxPlan"/> (and <see cref="CalloutPlan"/> for
/// callouts in many views) in Core, so the preview is exactly what Create does. Callouts go into
/// every ticked view that shows the box; the active view starts ticked. The window reads the selection when it opens without starting a pick; Use
/// Selection picks when nothing is selected. Choices are remembered when Create runs.
/// </remarks>
public sealed partial class SectionBoxViewModel : ObservableObject
{
    /// <summary>Window title and report title.</summary>
    public const string Title = "Section and Callout Box";

    /// <summary>Above this many views Create asks first.</summary>
    public const int ConfirmAbove = 10;

    /// <summary>Status shown while an offset cannot be read.</summary>
    internal const string OffsetError = "Offsets must be lengths, such as 300, 0.3 m or 1 ft.";

    private readonly ISectionBoxRepository _repository;
    private readonly IDialogService _dialogs;
    private readonly ISettingsStore _settings;
    private readonly List<string> _madeNames = [];
    private BoxSelection? _selection;
    private IReadOnlyList<PlannedBox> _plan = [];
    private IReadOnlyList<PlannedCallout> _callouts = [];
    private Dictionary<long, CalloutHost> _hosts = [];

    /// <summary>Creates the view model with the remembered choices. Call <see cref="LoadCommand"/> to read the selection.</summary>
    public SectionBoxViewModel(ISectionBoxRepository repository, IDialogService dialogs, ISettingsStore settings)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));

        var saved = _settings.Load<SectionBoxSettings>(SectionBoxSettings.Key);
        _source = saved.Source;
        _output = saved.Output;
        _grouping = saved.Grouping;
        _alignment = saved.Alignment;
        _sideOffset = saved.SideOffset;
        _verticalOffset = saved.VerticalOffset;
        _facing = saved.Facing;
        _cut = saved.Cut;
        _reuseActive3D = saved.ReuseActive3D;
        _openFirst = saved.OpenFirst;
        Hosts.CheckedChanged += (_, _) => Rebuild();
    }

    /// <summary>Callout only: the views to draw in. The active view starts ticked.</summary>
    public CheckList<long> Hosts { get; } = new();

    /// <summary>The views Create will make, refreshed on every change.</summary>
    public ObservableCollection<BoxPreviewRow> Preview { get; } = [];

    /// <summary>Fit around selected elements or rooms.</summary>
    [ObservableProperty]
    private BoxSourceKind _source;

    /// <summary>What to make.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Is3D), nameof(IsSection), nameof(IsCallout), nameof(CanReuseActive3D), nameof(CreateText))]
    private BoxOutput _output;

    /// <summary>One box around everything, or one per item.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanReuseActive3D))]
    private BoxGrouping _grouping;

    /// <summary>Model axes or the tightest turn.</summary>
    [ObservableProperty]
    private BoxAlignment _alignment;

    /// <summary>Offset on the four sides, as typed (mm unless a unit is given).</summary>
    [ObservableProperty]
    private string _sideOffset;

    /// <summary>Offset at top and bottom, as typed.</summary>
    [ObservableProperty]
    private string _verticalOffset;

    /// <summary>Section facing.</summary>
    [ObservableProperty]
    private SectionFacing _facing;

    /// <summary>Section cut plane.</summary>
    [ObservableProperty]
    private SectionCut _cut;

    /// <summary>Put one 3D box on the active 3D view rather than a new view.</summary>
    [ObservableProperty]
    private bool _reuseActive3D;

    /// <summary>Open the first new 3D view or section.</summary>
    [ObservableProperty]
    private bool _openFirst;

    /// <summary>Start of each new view's name; empty for the default.</summary>
    [ObservableProperty]
    private string _baseName = string.Empty;

    /// <summary>The view active when the selection was read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanReuseActive3D), nameof(ActiveViewText))]
    private ActiveViewInfo? _activeView;

    /// <summary>"3 rooms" once loaded.</summary>
    [ObservableProperty]
    private string _subtitle = string.Empty;

    /// <summary>Short count for the source card's tag.</summary>
    [ObservableProperty]
    private string _sourceCount = "none";

    /// <summary>Summary line above the preview.</summary>
    [ObservableProperty]
    private string _previewText = string.Empty;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Reading the selection...");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand), nameof(LoadCommand))]
    private bool _isBusy;

    /// <summary>A 3D section box is chosen.</summary>
    public bool Is3D => Output == BoxOutput.SectionBox3D;

    /// <summary>A section is chosen.</summary>
    public bool IsSection => Output == BoxOutput.Section;

    /// <summary>A callout is chosen.</summary>
    public bool IsCallout => Output == BoxOutput.Callout;

    /// <summary>The active view is 3D and one box is asked for, so it can take the box.</summary>
    public bool CanReuseActive3D => Is3D && Grouping == BoxGrouping.Together && ActiveView?.Kind == ActiveViewKind.ThreeD;

    /// <summary>"In: Level 1" for the window.</summary>
    public string ActiveViewText => ActiveView is null ? "No view read yet" : $"Active view: {ActiveView.Describe()}";

    /// <summary>Main button text.</summary>
    public string CreateText => Output switch
    {
        BoxOutput.SectionBox3D => "Apply Box",
        BoxOutput.Section => "Create Section",
        _ => "Create Callout",
    };

    /// <summary>Reads the current selection; when it holds nothing usable, asks the user to pick.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task LoadAsync() => RunBusyAsync("loading failed", () => ReadAsync(pick: true));

    /// <summary>Reads the selection without starting a pick (when the window opens).</summary>
    public Task InitialiseAsync() => RunBusyAsync("loading failed", () => ReadAsync(pick: false));

    private bool IsIdle() => !IsBusy;

    private bool CanCreate() => !IsBusy && (IsCallout ? _callouts.Count > 0 : _plan.Count > 0);

    /// <summary>Makes the previewed views in one Undo step.</summary>
    [RelayCommand(CanExecute = nameof(CanCreate))]
    private Task CreateAsync() => RunBusyAsync("failed", async () =>
    {
        var selection = _selection!;
        var options = Options();
        if (options is null)
        {
            Status = StatusMessage.Error(OffsetError);
            return;
        }

        // The user may have switched views since the selection was read.
        ActiveView = await _repository.ActiveViewAsync().ConfigureAwait(true);
        Rebuild();
        var count = IsCallout ? _callouts.Count : _plan.Count;
        if (count > ConfirmAbove && !_dialogs.Confirm(Title, $"Make {Plural.Of(count, "view")}?", "Make them"))
        {
            Status = StatusMessage.Info("Cancelled. Nothing was changed.");
            return;
        }

        SaveSettings();
        Status = StatusMessage.Info("Making views...");
        var reuse = CanReuseActive3D && ReuseActive3D;
        var outcome = await _repository.CreateAsync(selection.Document, new BoxRequest(options, _plan, reuse, OpenFirst, IsCallout ? _callouts : null)).ConfigureAwait(true);

        _madeNames.AddRange(outcome.Created);
        var made = reuse && outcome.Created.Count > 0
            ? $"Section box set on {outcome.Created[0]}"
            : $"Made {Plural.Of(outcome.Created.Count, "view")}";
        if (outcome.Opened is not null)
        {
            made += $", opened {outcome.Opened}";
        }

        Status = outcome.Failures.Count == 0
            ? StatusMessage.Success(made + ".")
            : StatusMessage.Error($"{made}; {Plural.Of(outcome.Failures.Count, "box", "boxes")} failed: {outcome.Failures[0]}");
        Rebuild(); // New names are taken now.
    });

    partial void OnSourceChanged(BoxSourceKind value) => _ = RunBusyAsync("loading failed", () => ReadAsync(pick: false));

    partial void OnOutputChanged(BoxOutput value) => Rebuild();

    partial void OnGroupingChanged(BoxGrouping value) => Rebuild();

    partial void OnAlignmentChanged(BoxAlignment value) => Rebuild();

    partial void OnSideOffsetChanged(string value) => Rebuild();

    partial void OnVerticalOffsetChanged(string value) => Rebuild();

    partial void OnBaseNameChanged(string value) => Rebuild();

    /// <summary>The options as typed, in feet; null when an offset is not a length.</summary>
    internal SectionBoxOptions? Options()
    {
        var side = Length.ParseMillimetres(SideOffset);
        var vertical = Length.ParseMillimetres(VerticalOffset);
        if (side is null || vertical is null)
        {
            return null;
        }

        return new SectionBoxOptions(Output, Grouping, Alignment, Length.MmToFeet(side.Value), Length.MmToFeet(vertical.Value), BaseName)
        {
            Facing = Facing,
            Cut = Cut,
        };
    }

    private async Task ReadAsync(bool pick)
    {
        await ReadHostsAsync().ConfigureAwait(true);
        var selection = await _repository.LoadAsync(Source, pick).ConfigureAwait(true);
        _selection = selection;
        _madeNames.Clear();
        if (selection is null)
        {
            ActiveView = await _repository.ActiveViewAsync().ConfigureAwait(true);
            Subtitle = string.Empty;
            SourceCount = "none";
            Rebuild();
            Status = StatusMessage.Info(Source == BoxSourceKind.Rooms
                ? "No rooms selected. Select rooms or spaces, then click Use Revit selection (or click it to pick)."
                : "Nothing selected. Select elements, then click Use Revit selection (or click it to pick).");
            return;
        }

        ActiveView = selection.ActiveView;
        var noun = Source == BoxSourceKind.Rooms ? "room" : "element";
        SourceCount = Plural.Of(selection.Sources.Count, noun);
        Subtitle = SourceCount;
        Rebuild();
        var skipped = selection.Sources.Count(s => !s.HasGeometry);
        if (Status.Text != OffsetError)
        {
            Status = skipped > 0
                ? StatusMessage.Info($"{Plural.Of(skipped, noun)} without geometry (unplaced or not enclosed) left out.")
                : StatusMessage.Info("Ready.");
        }
    }

    /// <summary>Reads the views a callout can go in, keeping the ticks; the first read ticks the active view.</summary>
    private async Task ReadHostsAsync()
    {
        var first = _hosts.Count == 0;
        var ticked = Hosts.CheckedValues.ToHashSet();
        if (first)
        {
            var active = await _repository.ActiveViewAsync().ConfigureAwait(true);
            ticked.Add(active.Id);
        }

        var hosts = await _repository.HostsAsync().ConfigureAwait(true);
        _hosts = hosts.ToDictionary(h => h.Id);
        Hosts.Reset(hosts.Select(h => new SelectableItem<long>(h.Id, h.Name, h.Kind, ticked.Contains(h.Id))), keepOrder: true);
    }

    /// <summary>Refits and renames the preview from the current choices. Pure: nothing reaches Revit.</summary>
    internal void Rebuild()
    {
        Preview.Clear();
        _plan = [];
        _callouts = [];
        CreateCommand.NotifyCanExecuteChanged();
        if (_selection is null)
        {
            PreviewText = "Nothing to fit yet.";
            return;
        }

        var options = Options();
        if (options is null)
        {
            PreviewText = "Fix the offsets to see the preview.";
            Status = StatusMessage.Error(OffsetError);
            return;
        }

        var names = _selection.ViewNames.Concat(_madeNames).ToList();
        _plan = SectionBoxPlan.Build(_selection.Sources, options, _selection.Kind, names);
        if (IsCallout)
        {
            RebuildCallouts(names);
            return;
        }

        foreach (var planned in _plan)
        {
            Preview.Add(Row(planned.Name, planned.Box));
        }

        var dropped = Grouping == BoxGrouping.Each ? Math.Max(0, _selection.Sources.Count(s => s.HasGeometry) - _plan.Count) : 0;
        PreviewText = _plan.Count == 0
            ? "None of the selection has geometry to fit around."
            : $"{Plural.Of(_plan.Count, "view")} to make" + (dropped > 0 ? $" (first {SectionBoxPlan.MaxViews}; {dropped} more left out)" : string.Empty);
        if (Status.Text == OffsetError)
        {
            Status = StatusMessage.Info("Ready.");
        }

        CreateCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The callout half of <see cref="Rebuild"/>: every box in every ticked view that shows it.</summary>
    private void RebuildCallouts(IReadOnlyList<string> names)
    {
        var hosts = Hosts.CheckedValues.Select(id => _hosts.GetValueOrDefault(id)).OfType<CalloutHost>().ToList();
        _callouts = CalloutPlan.Spread(_plan, hosts, names);
        foreach (var callout in _callouts)
        {
            Preview.Add(Row($"{callout.Host.Name} › {callout.Name}", callout.Box.Box));
        }

        PreviewText = _plan.Count == 0
            ? "None of the selection has geometry to fit around."
            : hosts.Count == 0
            ? "Tick the views to draw in."
            : _callouts.Count == 0
                ? "None of the ticked views shows the boxes."
                : $"{Plural.Of(_callouts.Count, "callout")} to make";
        if (Status.Text == OffsetError)
        {
            Status = StatusMessage.Info("Ready.");
        }

        CreateCommand.NotifyCanExecuteChanged();
    }

    private static BoxPreviewRow Row(string name, OrientedBox b)
    {
        string Mm(double feet) => Length.FeetToMm(feet).ToString("N0", CultureInfo.CurrentCulture);
        var turn = Angle.RadiansToDegrees(b.Angle);
        return new BoxPreviewRow(
            name,
            $"{Mm(b.Width)} × {Mm(b.Depth)} × {Mm(b.Height)} mm",
            turn < 0.05 ? "0°" : turn.ToString("0.#", CultureInfo.CurrentCulture) + "°");
    }

    private void SaveSettings() => _settings.Save(SectionBoxSettings.Key, new SectionBoxSettings
    {
        Source = Source,
        Output = Output,
        Grouping = Grouping,
        Alignment = Alignment,
        SideOffset = SideOffset,
        VerticalOffset = VerticalOffset,
        Facing = Facing,
        Cut = Cut,
        ReuseActive3D = ReuseActive3D,
        OpenFirst = OpenFirst,
    });

    private async Task RunBusyAsync(string failure, Func<Task> work)
    {
        IsBusy = true;
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (ModelChangedException)
        {
            // Element ids mean nothing in another model: drop them rather than pick again unasked.
            _selection = null;
            Subtitle = string.Empty;
            SourceCount = "none";
            Rebuild();
            Status = StatusMessage.Error("The active model changed. Select elements in it, then click Use Revit selection.");
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: {failure}", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
