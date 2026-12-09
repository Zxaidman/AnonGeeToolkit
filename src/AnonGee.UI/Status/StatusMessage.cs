namespace AnonGee.UI.Status;

/// <summary>The kind of message a tool window's status badge shows.</summary>
public enum StatusKind
{
    /// <summary>Neutral information ("12 line styles in model").</summary>
    Info,

    /// <summary>The last action worked.</summary>
    Success,

    /// <summary>The last action failed or was refused.</summary>
    Error,
}

/// <summary>What the status badge in a window footer shows.</summary>
/// <param name="Kind">Badge colour.</param>
/// <param name="Text">One line of text.</param>
public sealed record StatusMessage(StatusKind Kind, string Text)
{
    /// <summary>An information message.</summary>
    public static StatusMessage Info(string text) => new(StatusKind.Info, text);

    /// <summary>A success message.</summary>
    public static StatusMessage Success(string text) => new(StatusKind.Success, text);

    /// <summary>An error message.</summary>
    public static StatusMessage Error(string text) => new(StatusKind.Error, text);
}
