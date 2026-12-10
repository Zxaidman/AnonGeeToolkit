using AnonGee.UI.Lists;

namespace AnonGee.UI.Dialogs;

/// <summary>What a pick-list dialog shows. The C# counterpart of pyRevit's <c>forms.SelectFromList</c>.</summary>
/// <typeparam name="T">The value behind each row.</typeparam>
/// <param name="Title">Window title (the tool name).</param>
/// <param name="Prompt">One line above the list, for example "Categories to unjoin".</param>
/// <param name="Items">The rows. Pre-ticked rows start ticked in a multi-select list.</param>
/// <param name="ConfirmText">Text of the confirm button, for example "Unjoin".</param>
/// <param name="AllowMultiple">Tick boxes when true; a single highlighted row when false.</param>
public sealed record PickListRequest<T>(
    string Title,
    string Prompt,
    IReadOnlyList<SelectableItem<T>> Items,
    string ConfirmText = "OK",
    bool AllowMultiple = true)
{
    /// <summary>Keeps the given order instead of sorting by label.</summary>
    public bool KeepOrder { get; init; }
}
