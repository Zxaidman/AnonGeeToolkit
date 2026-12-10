using AnonGee.Core.Diagnostics;
using AnonGee.Core.Text;
using AnonGee.Features.Rebar.Shared;
using AnonGee.Revit.Documents;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Rebar.ObscuredRebar;

/// <summary>
/// Obscured Rebar: set rebar Unobscured in the ticked views and tune each view's detail level
/// (Fine for 3D, Medium for plans, sections and elevations), in one transaction.
/// </summary>
/// <remarks>
/// Behaviour matches the pyRevit pushbutton (1.0.0): pre-selected rebar limits the change to
/// the selection, otherwise every rebar in the model; every view starts ticked; views with a
/// template keep their detail level. The selection is read when the window loads and on
/// Refresh; the window stays open after Apply.
/// </remarks>
public sealed partial class ObscuredRebarViewModel : ObservableObject
{
    private readonly IRebarViewRepository _repository;
    private DocumentKey? _document;
    private IReadOnlyList<long>? _selectedRebar;
    private int _rebarCount;

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    public ObscuredRebarViewModel(IRebarViewRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        Views.CheckedChanged += (_, _) =>
        {
            ApplyCommand.NotifyCanExecuteChanged();
            if (!IsBusy && _document is not null)
            {
                Status = StatusMessage.Info($"{Views.CheckedCount} of {Views.Items.Count} views selected");
            }
        };
    }

    /// <summary>Window title.</summary>
    public string Title { get; } = "Obscured Rebar";

    /// <summary>Views to change, by id.</summary>
    public CheckList<long> Views { get; } = new();

    /// <summary>"240 rebars (All)" or "12 rebars (Selection)" under the header.</summary>
    [ObservableProperty]
    private string _rebarCountText = string.Empty;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand))]
    private bool _isBusy;

    /// <summary>Reads views, the selection and rebar from the active model.</summary>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            await ReloadAsync().ConfigureAwait(true);
            Status = _rebarCount == 0 ? StatusMessage.Error("No rebars found in the document.")
                : Views.Items.Count == 0 ? StatusMessage.Error("No eligible views found in the document.")
                : StatusMessage.Info($"{Views.CheckedCount} of {Views.Items.Count} views selected");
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

    private bool CanApply() => !IsBusy && _rebarCount > 0 && Views.CheckedCount > 0;

    /// <summary>Sets the rebar Unobscured in every ticked view.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        var views = Views.CheckedValues;
        if (views.Count == 0 || _document is null)
        {
            Status = StatusMessage.Error("Select at least one view before applying.");
            return;
        }

        IsBusy = true;
        Status = StatusMessage.Info($"Processing {Plural.Of(_rebarCount, "rebar")} across {Plural.Of(views.Count, "view")}...");
        try
        {
            var result = await _repository.MakeUnobscuredAsync(_document, _selectedRebar, views).ConfigureAwait(true);
            var text = $"Updated {Plural.Of(result.Rebar, "rebar")} across {Plural.Of(result.Views, "view")}: "
                + $"{result.Unobscured} set Unobscured, {result.DetailLevelChanged} detail levels changed";
            if (result.SkippedTemplates > 0)
            {
                text += $", {result.SkippedTemplates} views kept their template's detail level";
            }

            if (result.Failed > 0)
            {
                text += $", {result.Failed} refused by Revit (see log)";
            }

            Status = StatusMessage.Success(text + ".");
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
            Status = StatusMessage.Error($"Transaction failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task TryReloadAsync()
    {
        try
        {
            await ReloadAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: reload failed", ex);
        }
    }

    private async Task ReloadAsync()
    {
        var snapshot = await _repository.LoadAsync(preferSelection: true).ConfigureAwait(true);
        _document = snapshot.Document;
        _selectedRebar = snapshot.SelectedRebarIds;
        _rebarCount = snapshot.RebarCount;
        RebarCountText = $"{Plural.Of(snapshot.RebarCount, "rebar")} {(snapshot.SelectedRebarIds is null ? "(All)" : "(Selection)")}";
        Views.Reset(snapshot.Views.Select(v => new SelectableItem<long>(v.Id, v.Name, v.TypeLabel, isChecked: true)), keepOrder: true);
        ApplyCommand.NotifyCanExecuteChanged();
    }
}
