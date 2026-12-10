using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Settings;
using AnonGee.Core.Sheets;
using AnonGee.Core.Tables;
using AnonGee.Core.Text;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Documentation.SheetManager;

/// <summary>A title block choice for the default drop-down; <see cref="Id"/> null means none.</summary>
/// <param name="Id">Type id, or null for "no title block".</param>
/// <param name="Name">"Family : Type".</param>
public sealed record TitleBlockChoice(long? Id, string Name)
{
    /// <summary>The "no title block" choice.</summary>
    public static TitleBlockChoice None { get; } = new(null, "(no title block)");

    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>One preview row.</summary>
/// <param name="Item">The plan for the row.</param>
public sealed record SheetPreviewRow(SheetPlanItem Item)
{
    /// <summary>Workbook row.</summary>
    public int Row => Item.SourceRow;

    /// <summary>Sheet number.</summary>
    public string Number => Item.Number;

    /// <summary>Sheet name.</summary>
    public string Name => Item.Name;

    /// <summary>"Create", "Update", "Unchanged", "Skip" or "Error".</summary>
    public string Action => Item.Action.ToString();

    /// <summary>True when the row is not applied because of an error.</summary>
    public bool IsError => Item.Action == SheetAction.Error;

    /// <summary>True when the row applies but part of it is left out.</summary>
    public bool HasWarning => Item.WillApply && Item.Problems.Count > 0;

    /// <summary>What changes and what is left out.</summary>
    public string Details => Item.Details;
}

/// <summary>Remembered between sessions.</summary>
public sealed class SheetManagerSettings
{
    /// <summary>Folder of the last workbook opened or saved.</summary>
    public string? LastFolder { get; set; }

    /// <summary>Last workbook path.</summary>
    public string? LastWorkbook { get; set; }

    /// <summary>"Family : Type" of the last default title block.</summary>
    public string? DefaultTitleBlock { get; set; }

    /// <summary>Update existing sheets.</summary>
    public bool UpdateExisting { get; set; } = true;

    /// <summary>Place the views of the Views column.</summary>
    public bool PlaceViews { get; set; } = true;
}

/// <summary>
/// The "Sheets from Excel" tab: pick a workbook and worksheet, see what each row will do,
/// export the model's sheets to start a list. Applying is run by <see cref="SheetManagerViewModel"/>.
/// </summary>
public sealed partial class SheetImportViewModel : ObservableObject
{
    /// <summary>Settings key.</summary>
    public const string SettingsKey = "SheetManager";

    private const string ExcelFilter = "Excel workbook (*.xlsx;*.xlsm)|*.xlsx;*.xlsm";

    private readonly ISheetListWorkbook _workbook;
    private readonly IDialogService _dialogs;
    private readonly ISettingsStore _settings;
    private readonly SheetManagerSettings _saved;
    private SheetCatalog _catalog = SheetCatalog.Empty;
    private SheetList? _list;
    private bool _restoring;

    /// <summary>Creates the tab.</summary>
    public SheetImportViewModel(ISheetListWorkbook workbook, IDialogService dialogs, ISettingsStore settings)
    {
        _workbook = workbook ?? throw new ArgumentNullException(nameof(workbook));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _saved = settings.Load<SheetManagerSettings>(SettingsKey);
        _updateExisting = _saved.UpdateExisting;
        _placeViews = _saved.PlaceViews;
    }

    /// <summary>Raised when the tab has something new to say in the footer.</summary>
    public event EventHandler<StatusMessage>? StatusChanged;

    /// <summary>Worksheets of the open workbook.</summary>
    public ObservableCollection<string> Worksheets { get; } = [];

    /// <summary>Default title block choices, "(no title block)" first.</summary>
    public ObservableCollection<TitleBlockChoice> TitleBlocks { get; } = [TitleBlockChoice.None];

    /// <summary>What each row will do.</summary>
    public ObservableCollection<SheetPreviewRow> Preview { get; } = [];

    /// <summary>The current plan, or null before a workbook is read.</summary>
    public SheetPlan? Plan { get; private set; }

    /// <summary>True when applying would change the model.</summary>
    public bool CanApply => Plan?.ToApply.Any() == true;

    /// <summary>Full path of the workbook.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WorkbookName), nameof(HasWorkbook))]
    [NotifyCanExecuteChangedFor(nameof(ReloadCommand))]
    private string _workbookPath = string.Empty;

    /// <summary>Worksheet to read.</summary>
    [ObservableProperty]
    private string? _selectedWorksheet;

    /// <summary>Title block for new sheets whose row names none.</summary>
    [ObservableProperty]
    private TitleBlockChoice _defaultTitleBlock = TitleBlockChoice.None;

    /// <summary>Change sheets that already exist.</summary>
    [ObservableProperty]
    private bool _updateExisting;

    /// <summary>Place the views listed in the Views column.</summary>
    [ObservableProperty]
    private bool _placeViews;

    /// <summary>"12 rows · header on row 3".</summary>
    [ObservableProperty]
    private string _previewText = "Open a workbook to preview it, or export this model's sheets to start one.";

    /// <summary>Count tags.</summary>
    [ObservableProperty]
    private int _createCount;

    /// <summary>Count tags.</summary>
    [ObservableProperty]
    private int _updateCount;

    /// <summary>Count tags.</summary>
    [ObservableProperty]
    private int _unchangedCount;

    /// <summary>Count tags.</summary>
    [ObservableProperty]
    private int _errorCount;

    /// <summary>The workbook's file name.</summary>
    public string WorkbookName => HasWorkbook ? Path.GetFileName(WorkbookPath) : "No workbook";

    /// <summary>True once a workbook is chosen.</summary>
    public bool HasWorkbook => WorkbookPath.Length > 0;

    /// <summary>Takes a fresh model snapshot and re-plans the open workbook against it.</summary>
    public void SetCatalog(SheetCatalog catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        var keep = DefaultTitleBlock.Id is null ? _saved.DefaultTitleBlock : DefaultTitleBlock.Name;
        _restoring = true;
        TitleBlocks.Clear();
        TitleBlocks.Add(TitleBlockChoice.None);
        foreach (var titleBlock in catalog.TitleBlocks)
        {
            TitleBlocks.Add(new TitleBlockChoice(titleBlock.Id, titleBlock.DisplayName));
        }

        DefaultTitleBlock = TitleBlocks.FirstOrDefault(t => t.Name == keep)
            ?? (catalog.TitleBlocks.Count > 0 ? TitleBlocks[1] : TitleBlockChoice.None);
        _restoring = false;

        // Reopen the last workbook once, so a second import is two clicks.
        if (!HasWorkbook && _saved.LastWorkbook is { Length: > 0 } last && File.Exists(last))
        {
            Open(last);
            return;
        }

        Replan();
    }

    /// <summary>Asks for a workbook and reads it.</summary>
    [RelayCommand]
    private void Browse()
    {
        var path = _dialogs.OpenFile("Open sheet list", ExcelFilter, _saved.LastFolder);
        if (path is not null)
        {
            Open(path);
        }
    }

    private bool CanReload() => HasWorkbook;

    /// <summary>Reads the workbook again, after editing it in Excel.</summary>
    [RelayCommand(CanExecute = nameof(CanReload))]
    private void Reload() => ReadList();

    /// <summary>Writes the model's sheets to a new workbook, ready to edit and import back.</summary>
    [RelayCommand]
    private void Export()
    {
        var path = _dialogs.SaveFile("Export sheet list", ExcelFilter, "Sheet list.xlsx", _saved.LastFolder);
        if (path is null)
        {
            return;
        }

        try
        {
            _workbook.Write(path, _catalog);
            Remember(path);
            Report(StatusMessage.Success($"Exported {Plural.Of(_catalog.Sheets.Count, "sheet")} to {Path.GetFileName(path)}"));
            Open(path);
        }
        catch (IOException ex)
        {
            Report(StatusMessage.Error($"Could not save: {ex.Message} Close the file in Excel and try again."));
        }
        catch (UnauthorizedAccessException ex)
        {
            Report(StatusMessage.Error($"Could not save: {ex.Message}"));
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        switch (e.PropertyName)
        {
            case nameof(SelectedWorksheet) when !_restoring:
                ReadList();
                break;
            case nameof(DefaultTitleBlock) or nameof(UpdateExisting) or nameof(PlaceViews) when !_restoring:
                SaveOptions();
                Replan();
                break;
        }
    }

    private void Open(string path)
    {
        try
        {
            var names = _workbook.SheetNames(path);
            _restoring = true;
            WorkbookPath = path;
            Worksheets.Clear();
            foreach (var name in names)
            {
                Worksheets.Add(name);
            }

            // Prefer a worksheet called "Sheets" (what export writes), else the first.
            SelectedWorksheet = names.FirstOrDefault(n => n.Equals(SheetListWorkbook.WorksheetName, StringComparison.OrdinalIgnoreCase))
                ?? (names.Count > 0 ? names[0] : null);
            _restoring = false;
            Remember(path);
            ReadList();
        }
#pragma warning disable CA1031 // Any unreadable file (locked, corrupt, not a workbook) is shown in the window, never thrown into Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _restoring = false;
            FileLog.Error("Sheet Manager: opening the workbook failed", ex);
            Fail($"Could not open {Path.GetFileName(path)}: {ex.Message}");
        }
    }

    private void ReadList()
    {
        if (!HasWorkbook)
        {
            return;
        }

        try
        {
            _list = _workbook.Read(WorkbookPath, SelectedWorksheet);
            Replan();
            Report(_list.Warnings.Count == 0
                ? StatusMessage.Info($"Read {Plural.Of(_list.Rows.Count, "row")} from {WorkbookName}")
                : StatusMessage.Info($"Read {Plural.Of(_list.Rows.Count, "row")} · {_list.Warnings[0]}"));
        }
        catch (TableFormatException ex)
        {
            Fail(ex.Message);
        }
#pragma warning disable CA1031 // As above: a bad workbook is a message, not a crash.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("Sheet Manager: reading the workbook failed", ex);
            Fail($"Could not read {WorkbookName}: {ex.Message}");
        }
    }

    private void Fail(string message)
    {
        _list = null;
        Replan();
        PreviewText = message;
        Report(StatusMessage.Error(message));
    }

    /// <summary>Plans the open list against the current catalog and options and fills the preview.</summary>
    internal void Replan()
    {
        Preview.Clear();
        if (_list is null)
        {
            Plan = null;
            CreateCount = UpdateCount = UnchangedCount = ErrorCount = 0;
            OnPropertyChanged(nameof(CanApply));
            return;
        }

        Plan = SheetPlanner.Plan(_list, _catalog, new SheetPlanOptions
        {
            UpdateExisting = UpdateExisting,
            PlaceViews = PlaceViews,
            DefaultTitleBlockId = DefaultTitleBlock.Id,
        });

        foreach (var item in Plan.Items)
        {
            Preview.Add(new SheetPreviewRow(item));
        }

        CreateCount = Plan.Count(SheetAction.Create);
        UpdateCount = Plan.Count(SheetAction.Update);
        UnchangedCount = Plan.Count(SheetAction.Unchanged) + Plan.Count(SheetAction.Skip);
        ErrorCount = Plan.Count(SheetAction.Error);
        var parameters = _list.ParameterColumns.Count == 0 ? string.Empty : $" · {Plural.Of(_list.ParameterColumns.Count, "parameter column")}";
        PreviewText = $"{Plural.Of(Plan.Items.Count, "row")} in {SelectedWorksheet}{parameters}";
        OnPropertyChanged(nameof(CanApply));
    }

    private void Remember(string path)
    {
        _saved.LastWorkbook = path;
        _saved.LastFolder = Path.GetDirectoryName(path);
        _settings.Save(SettingsKey, _saved);
    }

    private void SaveOptions()
    {
        _saved.UpdateExisting = UpdateExisting;
        _saved.PlaceViews = PlaceViews;
        _saved.DefaultTitleBlock = DefaultTitleBlock.Id is null ? null : DefaultTitleBlock.Name;
        _settings.Save(SettingsKey, _saved);
    }

    private void Report(StatusMessage message) => StatusChanged?.Invoke(this, message);
}
