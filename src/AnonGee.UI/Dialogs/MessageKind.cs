namespace AnonGee.UI.Dialogs;

/// <summary>What a message dialog is about; decides its accent and default button.</summary>
public enum MessageKind
{
    /// <summary>Plain information.</summary>
    Info,

    /// <summary>Something the user should know before going on.</summary>
    Warning,

    /// <summary>Something failed.</summary>
    Error,
}
