using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AnonGee.Revit.Documents;

/// <summary>Helpers for reaching the active model safely.</summary>
public static class UIApplicationExtensions
{
    /// <summary>The active model, or an explanatory exception when none is open.</summary>
    public static Document RequireActiveDocument(this UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("Open a model first.");
    }

    /// <summary>
    /// The active model, after checking it is the one <paramref name="expected"/> names.
    /// </summary>
    /// <exception cref="ModelChangedException">The user switched models.</exception>
    public static Document RequireDocument(this UIApplication app, DocumentKey expected)
    {
        var document = app.RequireActiveDocument();
        if (DocumentKey.Of(document) != expected)
        {
            throw new ModelChangedException();
        }

        return document;
    }
}
