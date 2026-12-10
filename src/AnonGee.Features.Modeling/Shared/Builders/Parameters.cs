using AnonGee.Core.Diagnostics;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>
/// The small parameter chores every builder repeats: set a built-in if it is writable, read a
/// level's or a type's name back. Never throws.
/// </summary>
public static class Parameters
{
    /// <summary>Sets a built-in parameter when it exists and is writable. True when it took.</summary>
    public static bool Set(Element element, BuiltInParameter builtIn, double value) => Try(element, builtIn, p => p.Set(value));

    /// <summary>Sets an element-id built-in parameter.</summary>
    public static bool Set(Element element, BuiltInParameter builtIn, ElementId value) => Try(element, builtIn, p => p.Set(value));

    /// <summary>Sets an integer built-in parameter.</summary>
    public static bool Set(Element element, BuiltInParameter builtIn, int value) => Try(element, builtIn, p => p.Set(value));

    /// <summary>Sets a text built-in parameter.</summary>
    public static bool Set(Element element, BuiltInParameter builtIn, string value) => Try(element, builtIn, p => p.Set(value));

    /// <summary>Sets a named text parameter (instance first). True when it took.</summary>
    public static bool SetText(Element element, string name, string value)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.LookupParameter(name) is not { IsReadOnly: false, StorageType: StorageType.String } parameter)
        {
            return false;
        }

        try
        {
            return parameter.Set(value);
        }
        catch (RevitException ex)
        {
            FileLog.Info($"'{name}' refused '{value}': {ex.Message}");
            return false;
        }
    }

    /// <summary>A named text parameter's value, or null.</summary>
    public static string? Text(Element element, string name) =>
        element?.LookupParameter(name) is { HasValue: true, StorageType: StorageType.String } parameter ? parameter.AsString() : null;

    /// <summary>The name of the level the first of these parameters points at, or "".</summary>
    public static string LevelName(Document document, Element element, params BuiltInParameter[] candidates)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(element);
        foreach (var builtIn in candidates)
        {
            if (element.get_Parameter(builtIn) is { StorageType: StorageType.ElementId } parameter && document.GetElement(parameter.AsElementId()) is Level level)
            {
                return level.Name;
            }
        }

        return document.GetElement(element.LevelId) is Level own ? own.Name : string.Empty;
    }

    /// <summary>The element's type name, or "".</summary>
    public static string TypeName(Document document, Element element) =>
        document.GetElement(element.GetTypeId())?.Name ?? string.Empty;

    private static bool Try(Element element, BuiltInParameter builtIn, Func<Parameter, bool> set)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.get_Parameter(builtIn) is not { IsReadOnly: false } parameter)
        {
            return false;
        }

        try
        {
            return set(parameter);
        }
        catch (Exception ex) when (ex is RevitException or ArgumentException)
        {
            FileLog.Info($"{builtIn} not set: {ex.Message}");
            return false;
        }
    }
}
