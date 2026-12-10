using System.Collections.ObjectModel;
using System.ComponentModel;
using AnonGee.Core.Annotation;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Results;
using AnonGee.Core.Settings;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Annotation.TagAnnotate;

/// <summary>The three jobs of Tag and Annotate, one tab each.</summary>
public enum AnnotateMode
{
    /// <summary>Tag untagged elements.</summary>
    Tag,

    /// <summary>Align, distribute or stack tags.</summary>
    Arrange,

    /// <summary>Dimension grids, levels and walls.</summary>
    Dimension,
}

/// <summary>One row of the Dimension tab's "in this view" table.</summary>
/// <param name="Name">"Grids", "Levels", "Walls".</param>
/// <param name="Count">How many the view shows.</param>
/// <param name="Note">What will happen to them.</param>
public sealed record DimensionRow(string Name, int Count, string Note);

/// <summary>
/// Tag and Annotate: tag untagged elements by category, arrange tags, and dimension grids,
/// levels and walls in the active view. One modeless window; each run is one Ctrl+Z.
/// </summary>
/// <remarks>
/// Builds on AutoDIM: the Dimension tab uses the same <c>SelfDimensioner</c>, with strings sized
/// in printed millimetres so they read the same at every view scale.
/// </remarks>
public sealed partial class TagAnnotateViewModel : ObservableObject
{
    private const double MaxPaperMm = 100.0;

    private static readonly HashSet<string> SummaryInputs =
    [
        nameof(Mode), nameof(ArrangeScope), nameof(Grids), nameof(Levels), nameof(BothEnds), nameof(Overall),
        nameof(WallThickness), nameof(SelectedWallsOnly), nameof(View),
    ];

    private readonly ITagAnnotateRepository _repository;
    private readonly ISettingsStore _settings;

    /// <summary>Creates the view model with the last-used options. Call <see cref="LoadCommand"/> to fill it.</summary>
    public TagAnnotateViewModel(ITagAnnotateRepository repository, ISettingsStore settings)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        var s = settings.Load<TagAnnotateSettings>(TagAnnotateSettings.Key);
        _mode = s.Mode;
        _position = s.Position;
        _offsetPaperMm = Clamp(s.OffsetPaperMm);
        _leader = s.Leader;
        _orientation = s.Orientation;
        _arrangeMode = s.ArrangeMode;
        _arrangeScope = s.ArrangeScope;
        _gapPaperMm = Clamp(s.GapPaperMm);
        _grids = s.Grids;
        _levels = s.Levels;
        _bothEnds = s.BothEnds;
        _overall = s.Overall;
        _insetPaperMm = Clamp(s.InsetPaperMm);
        _stringGapPaperMm = Clamp(s.StringGapPaperMm);
        _wallThickness = s.WallThickness;
        _selectedWallsOnly = s.SelectedWallsOnly;
        UpdateSummary();
    }

    /// <summary>Window title.</summary>
    public string Title { get; } = TagAnnotateCommand.Title;

    /// <summary>Taggable categories in the view.</summary>
    public ObservableCollection<CategoryRow> Categories { get; } = [];

    /// <summary>Grids, levels and walls in the view.</summary>
    public ObservableCollection<DimensionRow> DimensionRows { get; } = [];

    /// <summary>The last read of the active view.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ViewLabel))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private ViewSnapshot? _view;

    /// <summary>"Level 1 · 1:100", shown as a tag in the window.</summary>
    public string ViewLabel => View is null ? "No view read" : View.CanAnnotate ? $"{View.ViewName} · 1:{View.Scale}" : $"{View.ViewName} · can't annotate";

    /// <summary>The open tab.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeIndex), nameof(RunText), nameof(RunToolTip))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private AnnotateMode _mode;

    /// <summary><see cref="Mode"/> as a tab index.</summary>
    public int ModeIndex
    {
        get => (int)Mode;
        set => Mode = Enum.IsDefined(typeof(AnnotateMode), value) ? (AnnotateMode)value : AnnotateMode.Tag;
    }

    /// <summary>The main button's text for the open tab.</summary>
    public string RunText => Mode switch
    {
        AnnotateMode.Arrange => "Arrange Tags",
        AnnotateMode.Dimension => "Place Dimensions",
        _ => "Tag Untagged",
    };

    /// <summary>The main button's tooltip.</summary>
    public string RunToolTip => Mode switch
    {
        AnnotateMode.Arrange => "Move the tags in one step (one Undo)",
        AnnotateMode.Dimension => "Place every dimension in one step (one Undo)",
        _ => "Tag every untagged element of the ticked categories in one step (one Undo)",
    };

    /// <summary>What the open tab will do, under its table.</summary>
    [ObservableProperty]
    private string _summary = string.Empty;

    // ---- Tag tab ----

    /// <summary>Where new tags go.</summary>
    [ObservableProperty]
    private TagPosition _position;

    /// <summary>Gap between element and tag, printed mm.</summary>
    [ObservableProperty]
    private double _offsetPaperMm;

    /// <summary>Leaders on new tags.</summary>
    [ObservableProperty]
    private bool _leader;

    /// <summary>Text direction of new tags.</summary>
    [ObservableProperty]
    private TagOrientationChoice _orientation;

    // ---- Arrange tab ----

    /// <summary>Align, distribute or stack.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesGap))]
    private ArrangeMode _arrangeMode;

    /// <summary>Which tags.</summary>
    [ObservableProperty]
    private ArrangeScope _arrangeScope;

    /// <summary>Gap between stacked tags, printed mm.</summary>
    [ObservableProperty]
    private double _gapPaperMm;

    /// <summary>True for the Stack modes, which use <see cref="GapPaperMm"/>.</summary>
    public bool UsesGap => ArrangeMode is ArrangeMode.StackColumn or ArrangeMode.StackRow;

    // ---- Dimension tab ----

    /// <summary>Strings across grids.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private bool _grids;

    /// <summary>Strings across levels.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private bool _levels;

    /// <summary>Strings at both ends.</summary>
    [ObservableProperty]
    private bool _bothEnds;

    /// <summary>Overall strings outside chains of 3+.</summary>
    [ObservableProperty]
    private bool _overall;

    /// <summary>Inset from the datum ends, printed mm.</summary>
    [ObservableProperty]
    private double _insetPaperMm;

    /// <summary>Gap between chain and overall string, printed mm.</summary>
    [ObservableProperty]
    private double _stringGapPaperMm;

    /// <summary>Wall thickness dimensions.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private bool _wallThickness;

    /// <summary>Only the selected walls.</summary>
    [ObservableProperty]
    private bool _selectedWallsOnly;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(LoadCommand))]
    private bool _isBusy;

    /// <summary>Reads the active view again (after switching views or changing the selection).</summary>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            await ReloadAsync().ConfigureAwait(true);
            Status = View is { CanAnnotate: true }
                ? StatusMessage.Info($"Read {View.ViewName}")
                : StatusMessage.Error("Open a plan, section or elevation, then click Refresh.");
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: loading failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanLoad() => !IsBusy;

    private bool CanRun() => !IsBusy && View is { CanAnnotate: true } && Mode switch
    {
        AnnotateMode.Tag => TagRequests().Count > 0,
        AnnotateMode.Dimension => Grids || Levels || WallThickness,
        _ => true, // Arrange reads the selection when it runs, which may be newer than the snapshot.
    };

    /// <summary>Runs the open tab's job in one transaction, then reads the view again.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        if (View is not { CanAnnotate: true } view)
        {
            return;
        }

        SaveSettings();
        IsBusy = true;
        try
        {
            Status = StatusMessage.Info("Working...");
            Status = Mode switch
            {
                AnnotateMode.Arrange => DescribeArrange(await _repository.ArrangeAsync(view, ArrangeOptions).ConfigureAwait(true)),
                AnnotateMode.Dimension => DescribeDimensions(await _repository.DimensionAsync(view, DimensionOptions).ConfigureAwait(true)),
                _ => DescribeTags(await _repository.TagAsync(view, TagRequests(), TagOptions).ConfigureAwait(true)),
            };
            await ReloadAsync().ConfigureAwait(true);
        }
        catch (ModelChangedException ex)
        {
            Status = StatusMessage.Error(ex.Message);
            await TryReloadAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title} failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>The ticked categories that can be tagged, with their tag types.</summary>
    public IReadOnlyList<TagRequest> TagRequests() =>
        Categories
            .Where(r => r.IsChecked && r.CanTag && r.SelectedTagType is not null)
            .Select(r => new TagRequest(r.Coverage.CategoryId, r.SelectedTagType!.Id))
            .ToList();

    /// <summary>Tag options as the inputs stand.</summary>
    public TagOptions TagOptions => new(Position, OffsetPaperMm, Leader, Orientation);

    /// <summary>Arrange options as the inputs stand.</summary>
    public ArrangeOptions ArrangeOptions => new(ArrangeMode, ArrangeScope, GapPaperMm);

    /// <summary>Dimension options as the inputs stand.</summary>
    public DimensionOptions DimensionOptions =>
        new(Grids, Levels, BothEnds, Overall, InsetPaperMm, StringGapPaperMm, WallThickness, SelectedWallsOnly);

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is not null && SummaryInputs.Contains(e.PropertyName))
        {
            UpdateSummary();
        }
    }

    partial void OnOffsetPaperMmChanged(double value) => ClampInto(value, v => OffsetPaperMm = v);

    partial void OnGapPaperMmChanged(double value) => ClampInto(value, v => GapPaperMm = v);

    partial void OnInsetPaperMmChanged(double value) => ClampInto(value, v => InsetPaperMm = v);

    partial void OnStringGapPaperMmChanged(double value) => ClampInto(value, v => StringGapPaperMm = v);

    private static double Clamp(double value) => double.IsFinite(value) ? Math.Clamp(value, 0.0, MaxPaperMm) : 0.0;

    private static void ClampInto(double value, Action<double> set)
    {
        var clamped = Clamp(value);
        if (!clamped.Equals(value))
        {
            set(clamped);
        }
    }

    private static StatusMessage DescribeTags(OperationSummary summary) =>
        summary.Done == 0 && summary.Skipped == 0
            ? StatusMessage.Info("Nothing left to tag in this view")
            : StatusMessage.Success(summary.Describe("Placed", "tag", "Revit refused, see the log"));

    private static StatusMessage DescribeArrange(OperationSummary summary) =>
        summary.Done == 0 && summary.Skipped == 0
            ? StatusMessage.Info("Nothing moved: select 2 or more tags in this view, or they are already arranged")
            : StatusMessage.Success(summary.Describe("Moved", "tag", "pinned or not movable"));

    private static StatusMessage DescribeDimensions(OperationSummary summary) =>
        summary.Done == 0 && summary.Skipped == 0
            ? StatusMessage.Info("Nothing to dimension: need 2+ parallel grids or levels, or walls")
            : summary.Done == 0
                ? StatusMessage.Error(summary.Describe("Placed", "dimension", "no usable references"))
                : StatusMessage.Success(summary.Describe("Placed", "dimension", "no usable references"));

    private void SaveSettings() => _settings.Save(TagAnnotateSettings.Key, new TagAnnotateSettings
    {
        Mode = Mode,
        Position = Position,
        OffsetPaperMm = OffsetPaperMm,
        Leader = Leader,
        Orientation = Orientation,
        ArrangeMode = ArrangeMode,
        ArrangeScope = ArrangeScope,
        GapPaperMm = GapPaperMm,
        Grids = Grids,
        Levels = Levels,
        BothEnds = BothEnds,
        Overall = Overall,
        InsetPaperMm = InsetPaperMm,
        StringGapPaperMm = StringGapPaperMm,
        WallThickness = WallThickness,
        SelectedWallsOnly = SelectedWallsOnly,
    });

    private async Task TryReloadAsync()
    {
        try
        {
            await ReloadAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // A failed refresh only leaves the old snapshot on screen.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: reload failed", ex);
        }
    }

    private async Task ReloadAsync()
    {
        var snapshot = await _repository.LoadAsync().ConfigureAwait(true);

        // Keep the user's ticks and tag-type picks across a refresh of the same categories.
        var previous = Categories.ToDictionary(r => r.Coverage.CategoryId);
        foreach (var row in Categories)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        Categories.Clear();
        foreach (var coverage in snapshot.Categories)
        {
            var row = new CategoryRow(coverage);
            if (previous.TryGetValue(coverage.CategoryId, out var old))
            {
                row.IsChecked = old.IsChecked && row.CanTag;
                row.SelectedTagType = coverage.TagTypes.FirstOrDefault(t => t.Id == old.SelectedTagType?.Id) ?? row.SelectedTagType;
            }

            row.PropertyChanged += OnRowChanged;
            Categories.Add(row);
        }

        DimensionRows.Clear();
        DimensionRows.Add(new DimensionRow("Grids", snapshot.Grids, snapshot.Grids >= 2 ? "Strings per direction" : "Need 2 or more"));
        DimensionRows.Add(new DimensionRow("Levels", snapshot.Levels, snapshot.Levels >= 2 ? "One string" : "Need 2 or more (sections, elevations)"));
        DimensionRows.Add(new DimensionRow("Walls", snapshot.Walls, $"{snapshot.SelectedWalls} selected"));

        View = snapshot;
        UpdateSummary();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        UpdateSummary();
        RunCommand.NotifyCanExecuteChanged();
    }

    private void UpdateSummary()
    {
        if (View is not { CanAnnotate: true } view)
        {
            Summary = "Open a plan, section or elevation, then click Refresh.";
            return;
        }

        Summary = Mode switch
        {
            AnnotateMode.Arrange => ArrangeScope == ArrangeScope.Selected
                ? $"{Plural.Of(view.SelectedTags, "tag")} selected · {Plural.Of(view.TagsInView, "tag")} in view. Select tags in Revit, then Refresh."
                : $"All {Plural.Of(view.TagsInView, "tag")} in this view will move.",
            AnnotateMode.Dimension => DimensionSummary(view),
            _ => TagSummary(),
        };
    }

    private string TagSummary()
    {
        var ticked = Categories.Where(r => r.IsChecked && r.CanTag).ToList();
        var missing = Categories.Where(r => r.IsWarning).Select(r => r.Name).ToList();
        var text = ticked.Count == 0
            ? "Tick a category with untagged elements."
            : $"{Plural.Of(ticked.Sum(r => r.Untagged), "element")} to tag in {Plural.Of(ticked.Count, "category", "categories")}.";
        return missing.Count == 0 ? text : $"{text} No tag family loaded for {string.Join(", ", missing)}.";
    }

    private string DimensionSummary(ViewSnapshot view)
    {
        var parts = new List<string>();
        if (Grids)
        {
            parts.Add(Plural.Of(view.Grids, "grid"));
        }

        if (Levels)
        {
            parts.Add(Plural.Of(view.Levels, "level"));
        }

        if (WallThickness)
        {
            parts.Add(SelectedWallsOnly ? $"{Plural.Of(view.SelectedWalls, "selected wall")}" : Plural.Of(view.Walls, "wall"));
        }

        return parts.Count == 0 ? "Tick grids, levels or walls." : $"Dimensions for {string.Join(" · ", parts)}.";
    }
}
