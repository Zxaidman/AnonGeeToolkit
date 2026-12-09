using Autodesk.Revit.DB;

namespace AnonGee.Revit.Documents;

/// <summary>
/// Identifies the model a window loaded its list from, so a later action can refuse
/// to run against a different model.
/// </summary>
/// <remarks>
/// A modeless window stays open while the user switches models. Element ids are only
/// meaningful in the model they came from, so deleting "id 123" in the wrong model
/// would remove an unrelated element. Every write checks the key first.
/// </remarks>
public sealed record DocumentKey(string Title, string PathName)
{
    /// <summary>The key of <paramref name="document"/>.</summary>
    public static DocumentKey Of(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new DocumentKey(document.Title, document.PathName ?? string.Empty);
    }
}

/// <summary>Thrown when the active model is not the one a window's data came from.</summary>
public sealed class ModelChangedException : InvalidOperationException
{
    /// <summary>Creates the exception with the standard message.</summary>
    public ModelChangedException()
        : base("The active model changed since this list was loaded. The list has been refreshed; check it and try again.")
    {
    }

    /// <summary>Creates the exception with a custom message.</summary>
    public ModelChangedException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a custom message and inner exception.</summary>
    public ModelChangedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
