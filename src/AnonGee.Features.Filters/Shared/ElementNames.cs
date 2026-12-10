using Autodesk.Revit.DB;

namespace AnonGee.Features.Filters.Shared;

/// <summary>The family and type an element shows in a preview grid.</summary>
public static class ElementNames
{
    /// <summary>"N/A" when an element has no type (the Python tools' wording).</summary>
    public const string Missing = "N/A";

    /// <summary>
    /// The element's family: its type's family name ("Basic Wall" for a system family too),
    /// else its category name, else <see cref="Missing"/>.
    /// </summary>
    public static string Family(Element element, ElementType? type)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (type is not null && !string.IsNullOrEmpty(type.FamilyName))
        {
            return type.FamilyName;
        }

        return element.Category?.Name ?? Missing;
    }

    /// <summary>The element's type name, or <see cref="Missing"/>.</summary>
    public static string Type(ElementType? type) => type?.Name is { Length: > 0 } name ? name : Missing;

    /// <summary>The element's type, or null when it has none.</summary>
    public static ElementType? TypeOf(Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var typeId = element.GetTypeId();
        return typeId == ElementId.InvalidElementId ? null : element.Document.GetElement(typeId) as ElementType;
    }
}
