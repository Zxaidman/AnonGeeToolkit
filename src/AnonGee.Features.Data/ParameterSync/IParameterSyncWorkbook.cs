using AnonGee.Core.ParameterSync;

namespace AnonGee.Features.Data.ParameterSync;

/// <summary>Writes and reads Parameter Sync workbooks. File work runs off the UI thread.</summary>
public interface IParameterSyncWorkbook
{
    /// <summary>Writes <paramref name="table"/> to <paramref name="path"/> (replacing it).</summary>
    /// <exception cref="System.IO.IOException">The file is open in Excel or the folder is not writable.</exception>
    Task WriteAsync(string path, SyncTable table);

    /// <summary>Reads an edited workbook back.</summary>
    /// <exception cref="SyncFormatException">The workbook has no sheet with element ids, or is from a newer version.</exception>
    /// <exception cref="System.IO.IOException">The file cannot be read.</exception>
    Task<SyncImport> ReadAsync(string path);

    /// <summary>Opens <paramref name="path"/> in Excel. Never throws.</summary>
    void Open(string path);
}
