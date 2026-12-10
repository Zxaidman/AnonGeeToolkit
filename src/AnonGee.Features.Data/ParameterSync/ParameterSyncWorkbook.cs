using AnonGee.Core.ParameterSync;
using AnonGee.Excel;
using AnonGee.UI.Shell;

namespace AnonGee.Features.Data.ParameterSync;

/// <summary>
/// Default <see cref="IParameterSyncWorkbook"/>: the layout comes from
/// <see cref="SyncWorkbookLayout"/>, the file from the shared <see cref="WorkbookWriter"/> and
/// <see cref="WorkbookReader"/> (ClosedXML; Excel itself is not needed).
/// </summary>
public sealed class ParameterSyncWorkbook : IParameterSyncWorkbook
{
    private readonly TimeProvider _clock;

    /// <summary>Creates the service.</summary>
    public ParameterSyncWorkbook()
        : this(TimeProvider.System)
    {
    }

    /// <summary>Creates the service with a clock (tests).</summary>
    public ParameterSyncWorkbook(TimeProvider clock) => _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    /// <inheritdoc />
    public Task WriteAsync(string path, SyncTable table)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(table);
        var exported = _clock.GetUtcNow().UtcDateTime;
        return Task.Run(() => WorkbookWriter.Write(path, SyncWorkbookLayout.ToSheets(table, exported).Select(ToTable)));
    }

    /// <inheritdoc />
    public Task<SyncImport> ReadAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Task.Run(() => SyncWorkbookLayout.Parse(WorkbookReader.ReadAll(path)));
    }

    /// <inheritdoc />
    public void Open(string path) => ShellFiles.TryOpen(path, ParameterSyncViewModel.Title);

    /// <summary>Maps a layout sheet onto the shared writer's table.</summary>
    internal static SheetTable ToTable(SyncSheet sheet) =>
        new(sheet.Name, sheet.Headers, sheet.Rows)
        {
            ReadOnlyColumns = sheet.ReadOnlyColumns,
            Hidden = sheet.Hidden,
            AutoFilter = !sheet.Hidden,
            FreezeHeader = !sheet.Hidden,
        };
}
