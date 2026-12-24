using System.Collections;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Elements;
using AnonGee.Core.ModelHealth;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.ModelHealth.Health;

/// <summary>
/// Model Health window: scan the active model, show a score with the checks behind it and the
/// warnings, in-place families and CAD files in detail, select any of them in the model, and
/// export the whole report to Excel or HTML in one click.
/// </summary>
/// <remarks>
/// Read-only: nothing here changes the model. The scan runs once when the window opens and
/// again on Rescan; it is not live, so the header says when it was read.
/// </remarks>
public sealed partial class ModelHealthViewModel : ObservableObject
{
    /// <summary>Window title.</summary>
    public const string ToolTitle = "Model Health";

    private readonly IModelHealthRepository _repository;
    private readonly IReportExporter _exporter;
    private readonly IDialogService _dialogs;
    private DocumentKey? _document;

    /// <summary>Creates the view model. Call <see cref="ScanCommand"/> to fill it.</summary>
    public ModelHealthViewModel(IModelHealthRepository repository, IReportExporter exporter, IDialogService dialogs)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _exporter = exporter ?? throw new ArgumentNullException(nameof(exporter));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
    }

    /// <summary>Window title.</summary>
    public string Title { get; } = ToolTitle;

    /// <summary>The last scan's evaluation, or null before the first scan.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReport), nameof(ScoreText), nameof(RatingText), nameof(Rating), nameof(ModelText), nameof(ReadText),
        nameof(WarningsHeader), nameof(InPlaceHeader), nameof(CadHeader))]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private HealthReport? _report;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Reading the model...");

    /// <summary>True while Revit is scanning or a file is being written.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(ExportCommand), nameof(SelectCommand))]
    private bool _isBusy;

    /// <summary>True once a scan has finished.</summary>
    public bool HasReport => Report is not null;

    /// <summary>"82".</summary>
    public string ScoreText => Report?.Score.ToString(CultureInfo.InvariantCulture) ?? "–";

    /// <summary>"Good", "Fair" or "Poor".</summary>
    public string RatingText => Report?.RatingText ?? "Not scanned";

    /// <summary>Rating as a status, for the tag colour.</summary>
    public HealthStatus Rating => Report?.Rating ?? HealthStatus.Info;

    /// <summary>Model name.</summary>
    public string ModelText => Report?.ModelName ?? string.Empty;

    /// <summary>"Read 14:05 · rescan after changes".</summary>
    public string ReadText => Report is null
        ? string.Empty
        : $"Read {Report.Scan.ReadAt.ToString("HH:mm", CultureInfo.CurrentCulture)} · Read again after changes";

    /// <summary>Every check, in rule order so the list stays stable between scans.</summary>
    public ObservableCollection<HealthMetric> Metrics { get; } = [];

    /// <summary>Warnings by type.</summary>
    public ObservableCollection<WarningGroup> WarningGroups { get; } = [];

    /// <summary>In-place families.</summary>
    public ObservableCollection<FamilyUsageInfo> InPlaceFamilies { get; } = [];

    /// <summary>Placed CAD files.</summary>
    public ObservableCollection<CadInstanceInfo> Cad { get; } = [];

    /// <summary>"Warnings · 1,204".</summary>
    public string WarningsHeader => Header("Warnings", Report?.Scan.Warnings.Count);

    /// <summary>"In-place families · 4".</summary>
    public string InPlaceHeader => Header("In-place families", Report?.InPlaceFamilies.Count);

    /// <summary>"CAD files · 7".</summary>
    public string CadHeader => Header("CAD files", Report?.Cad.Count);

    /// <summary>Reads the active model and evaluates it.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ScanAsync()
    {
        IsBusy = true;
        Status = StatusMessage.Info("Reading the model... large models take a few seconds");
        try
        {
            var snapshot = await _repository.ScanAsync().ConfigureAwait(true);
            _document = snapshot.Document;
            Show(HealthReport.Build(snapshot.Scan));
            Status = StatusMessage.Success($"Score {Report!.Score} / 100 · {Report.RatingText} · {Plural.Of(Report.Metrics.Count(m => m.Status == HealthStatus.Poor), "check")} need action");
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolTitle}: scan failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Selects the elements behind <paramref name="rows"/> (checks, warning types, families or
    /// CAD rows, mixed or not) and zooms to them.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SelectAsync(object? rows)
    {
        var ids = IdsOf(rows);
        if (_document is null || ids.Count == 0)
        {
            Status = StatusMessage.Error("Pick a row that lists model elements first.");
            return;
        }

        IsBusy = true;
        try
        {
            var selected = await _repository.SelectAsync(_document, ids).ConfigureAwait(true);
            Status = selected == ids.Count
                ? StatusMessage.Success($"Selected {Plural.Of(selected, "element")} in the model")
                : StatusMessage.Info($"Selected {Plural.Of(selected, "element")}; {ids.Count - selected} no longer exist. Press Read again to update the list.");
        }
        catch (ModelChangedException)
        {
            Status = StatusMessage.Error("The active model changed since the scan. Read again, then show it again.");
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolTitle}: select failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanExport() => !IsBusy && Report is not null;

    /// <summary>Asks where to save (Excel or HTML, by the chosen type), writes the full report and opens it.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        if (Report is null)
        {
            return;
        }

        var path = _dialogs.SaveFile($"{ToolTitle} — save report", _exporter.Filter, $"{SafeFileName(Report.ModelName)} - Model Health.xlsx");
        if (path is null)
        {
            return;
        }

        IsBusy = true;
        Status = StatusMessage.Info("Writing the report...");
        try
        {
            await _exporter.WriteAsync(path, HealthReportDocument.From(Report, Generator)).ConfigureAwait(true);
            Status = StatusMessage.Success($"Saved {Path.GetFileName(path)}");
            _exporter.Open(path);
        }
        catch (NotSupportedException ex)
        {
            Status = StatusMessage.Error(ex.Message);
        }
        catch (IOException ex)
        {
            FileLog.Error($"{ToolTitle}: writing {path} failed", ex);
            Status = StatusMessage.Error($"Could not write the file. Is it open in another program? {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            FileLog.Error($"{ToolTitle}: writing {path} failed", ex);
            Status = StatusMessage.Error("That folder is not writable. Choose another folder.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>The element ids behind any mix of report rows, without repeats.</summary>
    public static IReadOnlyCollection<long> IdsOf(object? rows)
    {
        var items = rows switch
        {
            null => [],
            string => [],
            IEnumerable many => many.Cast<object?>(),
            _ => [rows],
        };

        var ids = new SortedSet<long>();
        foreach (var item in items)
        {
            switch (item)
            {
                case HealthMetric metric: ids.UnionWith(metric.ElementIds); break;
                case WarningGroup group: ids.UnionWith(group.ElementIds); break;
                case FamilyUsageInfo family: ids.UnionWith(family.InstanceIds); break;
                case CadInstanceInfo cad: ids.Add(cad.Id); break;
                default: break;
            }
        }

        return ids;
    }

    /// <summary>A file name made from a model title: characters Windows refuses become "_".</summary>
    public static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var clean = new string((name ?? string.Empty).Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim(' ', '.');
        return clean.Length == 0 ? "Model" : clean;
    }

    private static string Generator { get; } =
        "AnonGee " + (typeof(ModelHealthViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? string.Empty);

    private static string Header(string name, int? count) =>
        count is { } n ? $"{name} · {n.ToString("#,##0", CultureInfo.CurrentCulture)}" : name;

    private bool IsIdle() => !IsBusy;

    private void Show(HealthReport report)
    {
        Report = report;
        Reset(Metrics, report.Metrics);
        Reset(WarningGroups, report.WarningGroups);
        Reset(InPlaceFamilies, report.InPlaceFamilies);
        Reset(Cad, report.Cad);
    }

    private static void Reset<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }
}
