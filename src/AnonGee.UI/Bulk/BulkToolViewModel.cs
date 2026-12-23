using System.Collections.ObjectModel;
using System.ComponentModel;
using AnonGee.Core.Bulk;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Elements;
using AnonGee.Core.Settings;
using AnonGee.Core.Text;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.UI.Bulk;

/// <summary>
/// The base of every Bulk window: element-type drop-down, tickable list, live preview, footer
/// status, busy state, and safe async load and apply. A tool adds its rules, its preview plan
/// and its apply call; the plan the preview shows is the plan Apply runs.
/// </summary>
/// <remarks>
/// <para>Rules are plain observable properties on the derived class; call <see cref="RefreshPreview"/>
/// when one changes (or list them in <see cref="PreviewProperties"/> and it happens automatically).</para>
/// <para>Choices: a tool writes its rules in <see cref="WriteChoices"/> and reads them back in
/// <see cref="ReadChoices"/> with its defaults as fallbacks. They are read before the first load,
/// saved when the window closes or a change is applied, and Reset reads an empty set.</para>
/// <para>No Revit types here (UI references Core only): the derived class keeps the model key its
/// repository returned and passes it back on apply.</para>
/// </remarks>
public abstract partial class BulkToolViewModel : ObservableObject, IRemembersChoices
{
    private IReadOnlyList<NamedItem> _items = [];
    private bool _choicesRead;

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    /// <param name="title">Window title: "Bulk Renumber".</param>
    /// <param name="picker">The element-type drop-down.</param>
    protected BulkToolViewModel(string title, BulkKindPicker picker)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Title = title;
        Picker = picker ?? throw new ArgumentNullException(nameof(picker));
        Picker.PropertyChanged += OnPickerChanged;
        List.CheckedChanged += (_, _) => OnTickedChanged();
    }

    /// <summary>Window title.</summary>
    public string Title { get; }

    /// <summary>The element-type drop-down.</summary>
    public BulkKindPicker Picker { get; }

    /// <summary>The kind the window works on now.</summary>
    public BulkKindInfo Info => Picker.Info;

    /// <summary>The items of the kind; the ticked ones are worked on.</summary>
    public CheckList<long> List { get; } = new();

    /// <summary>What Apply will do, row by row.</summary>
    public ObservableCollection<PreviewRow> Preview { get; } = [];

    /// <summary>"12 to change · 2 skipped", or why there is no preview yet.</summary>
    [ObservableProperty]
    private string _previewText = string.Empty;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private bool _isBusy;

    /// <summary>Every item loaded for the kind, in list order.</summary>
    protected IReadOnlyList<NamedItem> Items => _items;

    /// <summary>The ticked items, in list order.</summary>
    protected IReadOnlyList<NamedItem> TickedItems
    {
        get
        {
            var ticked = List.CheckedValues.ToHashSet();
            return _items.Where(i => ticked.Contains(i.Id)).ToList();
        }
    }

    /// <summary>How many items are ticked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTicked))]
    private int _tickedCount;

    /// <summary>True once at least one item is ticked: step 1 is done and step 2 opens.</summary>
    public bool HasTicked => TickedCount > 0;

    /// <summary>
    /// The main button's text, naming the result: "Renumber 12 sheets". Just the verb while
    /// nothing would change.
    /// </summary>
    public string ApplyText
    {
        get
        {
            var changes = Preview.Count(r => r.WillChange);
            return changes == 0 ? ApplyVerb : $"{ApplyVerb} {Plural.Of(changes, Info.Noun, Info.Plural)}";
        }
    }

    /// <summary>The main button's verb: "Renumber". Defaults to <see cref="Verb"/> with a capital.</summary>
    protected virtual string ApplyVerb => Verb.Length == 0 ? Verb : char.ToUpperInvariant(Verb[0]) + Verb[1..];

    /// <summary>
    /// Where "Use Revit selection" reads the selection; set by the command that opens the
    /// window. Null hides the button.
    /// </summary>
    public ISelectionSource? Selection
    {
        get => _selection;
        set
        {
            if (SetProperty(ref _selection, value))
            {
                OnPropertyChanged(nameof(CanTickSelection));
            }
        }
    }

    private ISelectionSource? _selection;

    /// <summary>True when the window can offer "Use Revit selection".</summary>
    public bool CanTickSelection => _selection is not null;

    /// <summary>Properties of the derived class whose change rebuilds the preview.</summary>
    protected virtual IReadOnlySet<string> PreviewProperties { get; } = new HashSet<string>();

    /// <summary>True when every item starts ticked (rename-like tools); false when the user picks (delete-like tools).</summary>
    protected virtual bool TickAllOnLoad => true;

    /// <summary>
    /// Whether <paramref name="item"/> starts ticked after a load. Defaults to <see cref="TickAllOnLoad"/>;
    /// a tool that starts from Revit's selection overrides it.
    /// </summary>
    protected virtual bool TickOnLoad(NamedItem item) => TickAllOnLoad;

    /// <summary>The verb in "12 to change": "renumber", "purge".</summary>
    protected virtual string Verb => "change";

    /// <summary>Lists the items of <paramref name="kind"/> in the active model, in the order to show them.</summary>
    protected abstract Task<IReadOnlyList<NamedItem>> LoadItemsAsync(BulkKindInfo kind);

    /// <summary>
    /// The preview for <paramref name="ticked"/> with the current rules. Throw
    /// <see cref="ArgumentException"/> with a short message when a rule is incomplete; it is shown
    /// above the table and Apply stays off.
    /// </summary>
    protected abstract IReadOnlyList<PreviewRow> BuildPreview(IReadOnlyList<NamedItem> ticked);

    /// <summary>Runs the current plan in Revit; returns the success message for the footer.</summary>
    protected abstract Task<string> ApplyPlanAsync();

    /// <summary>Reads the items of the selected kind from the active model.</summary>
    [RelayCommand]
    private Task LoadAsync() => RunAsync(async () =>
    {
        if (!_choicesRead)
        {
            _choicesRead = true;
            ReadChoicesSafely(Picker.LoadChoices());
        }

        await ReloadAsync().ConfigureAwait(true);
        return StatusMessage.Info($"{Plural.Of(_items.Count, Info.Noun, Info.Plural)} in model");
    });

    /// <summary>Ticks exactly the listed items that are selected in Revit.</summary>
    [RelayCommand]
    private Task TickSelectionAsync() => RunAsync(async () =>
    {
        if (_selection is null)
        {
            return Status;
        }

        var selected = await _selection.ReadAsync().ConfigureAwait(true);
        var found = List.Items.Count(i => selected.Contains(i.Value));
        if (found == 0)
        {
            return StatusMessage.Info($"None of the selected elements are {Info.Plural} in this list");
        }

        List.SetChecked(selected.Contains);
        return StatusMessage.Info($"{Plural.Of(found, Info.Noun, Info.Plural)} from Revit selection");
    });

    private bool CanApply() => !IsBusy && Preview.Any(r => r.WillChange);

    /// <summary>Runs what the preview shows, in one transaction (one Undo).</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplyAsync() => RunAsync(async () =>
    {
        var kind = Info.Key;
        try
        {
            var message = await ApplyPlanAsync().ConfigureAwait(true);
            Picker.RecordUse(kind);
            SaveChoices();
            await ReloadAsync().ConfigureAwait(true);
            return StatusMessage.Success(message);
        }
        catch (InvalidOperationException)
        {
            // Includes "the active model changed": show the list as it is now, then the error.
            await TryReloadAsync().ConfigureAwait(true);
            throw;
        }
    });

    /// <summary>
    /// Puts the rules back to how the tool starts, clears the search and ticks the list as on
    /// first open. The element type stays.
    /// </summary>
    [RelayCommand]
    private void Reset()
    {
        ReadChoicesSafely(new ToolChoices());
        List.SearchText = string.Empty;
        var start = _items.Where(TickOnLoad).Select(i => i.Id).ToHashSet();
        List.SetChecked(start.Contains);
        Picker.SaveChoices(new ToolChoices());
        RefreshPreview();
        Status = StatusMessage.Info("Back to the start");
    }

    /// <inheritdoc />
    public void SaveChoices()
    {
        var choices = new ToolChoices();
        try
        {
            WriteChoices(choices);
        }
#pragma warning disable CA1031 // A tool's bad choice must never stop the window closing.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: choices not saved", ex);
            return;
        }

        Picker.SaveChoices(choices);
    }

    /// <summary>Writes the tool's current rules to <paramref name="choices"/>. Default: none.</summary>
    protected virtual void WriteChoices(ToolChoices choices)
    {
    }

    /// <summary>
    /// Sets the tool's rules from <paramref name="choices"/>, using the tool's defaults for
    /// anything missing; an empty set is a reset. Default: none.
    /// </summary>
    protected virtual void ReadChoices(ToolChoices choices)
    {
    }

    private void ReadChoicesSafely(ToolChoices choices)
    {
        try
        {
            ReadChoices(choices);
        }
#pragma warning disable CA1031 // A bad saved file must never stop the window opening.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: saved choices unreadable; using defaults", ex);
            ReadChoices(new ToolChoices());
        }
    }

    /// <summary>Rebuilds the preview from the ticked items and the current rules.</summary>
    public void RefreshPreview()
    {
        Preview.Clear();
        try
        {
            foreach (var row in BuildPreview(TickedItems))
            {
                Preview.Add(row);
            }

            PreviewText = Preview.Count == 0
                ? $"Tick {Info.Plural} to preview"
                : PreviewSummary.Describe(Preview, Verb);
        }
        catch (ArgumentException ex)
        {
            Preview.Clear();
            PreviewText = ex.Message;
        }

        ApplyCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ApplyText));
    }

    private void OnTickedChanged()
    {
        TickedCount = List.CheckedCount;
        RefreshPreview();
    }

    /// <summary>
    /// Runs <paramref name="work"/> with the busy state on, showing its result in the footer and
    /// any failure as an error. Exceptions never escape: an async command's exception would reach Revit.
    /// </summary>
    protected async Task RunAsync(Func<Task<StatusMessage>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        IsBusy = true;
        try
        {
            Status = await work().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Show every failure in the window.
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

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPropertyChanged(e);
        if (e.PropertyName is not null && PreviewProperties.Contains(e.PropertyName))
        {
            RefreshPreview();
        }
    }

    /// <summary>Called after the items of a new kind are loaded, before the preview; load extra data here.</summary>
    protected virtual Task OnItemsLoadedAsync() => Task.CompletedTask;

    private async Task ReloadAsync()
    {
        _items = await LoadItemsAsync(Info).ConfigureAwait(true);
        List.SearchText = string.Empty;
        List.Reset(_items.Select(i => new SelectableItem<long>(i.Id, i.Name, i.Detail, isChecked: TickOnLoad(i))), keepOrder: true);
        await OnItemsLoadedAsync().ConfigureAwait(true);
        RefreshPreview();
    }

    private async Task TryReloadAsync()
    {
        try
        {
            await ReloadAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // A failed reload only leaves the old list.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: reload failed", ex);
        }
    }

    private async void OnPickerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(BulkKindPicker.Selected))
        {
            return;
        }

        OnPropertyChanged(nameof(Info));
        OnPropertyChanged(nameof(ApplyText));
        await LoadAsync().ConfigureAwait(true); // LoadAsync catches everything; async void is safe here.
    }
}
