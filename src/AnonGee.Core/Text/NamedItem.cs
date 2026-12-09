namespace AnonGee.Core.Text;

/// <summary>
/// A model element reduced to what a list window needs: its id and its name.
/// </summary>
/// <remarks>
/// View models hold these instead of Revit objects, so no Revit type ever outlives
/// the API call that produced it. <see cref="Id"/> is the Revit <c>ElementId.Value</c>.
/// </remarks>
/// <param name="Id">The element id value.</param>
/// <param name="Name">The element name as the model shows it.</param>
public sealed record NamedItem(long Id, string Name);
