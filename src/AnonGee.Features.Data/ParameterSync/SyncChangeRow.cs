using AnonGee.Core.ParameterSync;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Data.ParameterSync;

/// <summary>One line of the import preview, with its tick box.</summary>
public sealed partial class SyncChangeRow : ObservableObject
{
    /// <summary>Wraps <paramref name="change"/>; changes start ticked, conflicts and problems do not.</summary>
    public SyncChangeRow(SyncChange change)
    {
        Change = change ?? throw new ArgumentNullException(nameof(change));
        _isChecked = change.Status == SyncChangeStatus.Change && change.CanApply;
    }

    /// <summary>The line.</summary>
    public SyncChange Change { get; }

    /// <summary>Whether Apply writes it.</summary>
    [ObservableProperty]
    private bool _isChecked;

    /// <summary>False for lines that cannot be written; their box is disabled.</summary>
    public bool CanTick => Change.CanApply;

    /// <summary>Excel row number.</summary>
    public int Row => Change.SheetRow;

    /// <summary>"Walls · Basic Wall: Generic 200".</summary>
    public string Element => Change.Label.Length > 0 ? Change.Label : Change.UniqueId;

    /// <summary>Parameter name, "(element)" for a missing element.</summary>
    public string Parameter => Change.Column is { } c ? c.IsType ? c.Name + SyncKeys.TypeSuffix : c.Name : "(element)";

    /// <summary>The model's value now.</summary>
    public string Current => Change.Current;

    /// <summary>The workbook's value.</summary>
    public string New => Change.New;

    /// <summary>Short state for the tag: "Change", "Conflict", "Read-only"...</summary>
    public string State => Change.Status switch
    {
        SyncChangeStatus.Change => "Change",
        SyncChangeStatus.Conflict => "Conflict",
        SyncChangeStatus.Invalid => "Invalid",
        SyncChangeStatus.ReadOnly => "Read-only",
        SyncChangeStatus.MissingElement => "No element",
        SyncChangeStatus.MissingParameter => "No parameter",
        _ => Change.Status.ToString(),
    };

    /// <summary>True for lines that need attention (shown in the warning colour).</summary>
    public bool IsAttention => Change.Status != SyncChangeStatus.Change;

    /// <summary>Why, for anything but a plain change.</summary>
    public string Note => Change.Note;
}
