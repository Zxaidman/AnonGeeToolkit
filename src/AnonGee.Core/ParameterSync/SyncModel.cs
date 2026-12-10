namespace AnonGee.Core.ParameterSync;

/// <summary>How a parameter's value travels to Excel and back.</summary>
public enum SyncValueKind
{
    /// <summary>Text (<c>StorageType.String</c>).</summary>
    Text,

    /// <summary>A real number, in the project's display unit (lengths in mm in a metric model).</summary>
    Number,

    /// <summary>A whole number.</summary>
    WholeNumber,

    /// <summary>A Yes/No parameter, written "Yes" or "No".</summary>
    YesNo,

    /// <summary>An element reference, written "[id] name" (Level, Material, Phase...).</summary>
    ElementRef,
}

/// <summary>Where the exported elements came from.</summary>
public enum SyncSourceKind
{
    /// <summary>The elements a schedule lists; its fields are the default columns.</summary>
    Schedule,

    /// <summary>Every element of one model category.</summary>
    Category,
}

/// <summary>The schedule or category an export was made from.</summary>
/// <param name="Kind">Schedule or category.</param>
/// <param name="Id">Schedule view id, or category id.</param>
/// <param name="Name">Schedule or category name.</param>
public sealed record SyncSource(SyncSourceKind Kind, long Id, string Name);

/// <summary>One parameter column.</summary>
/// <param name="Name">The parameter name as Revit shows it.</param>
/// <param name="IsType">True for a type parameter (one value per type, shared by its instances).</param>
/// <param name="Kind">How the value is written.</param>
/// <param name="IsReadOnly">True when Revit will not let this parameter be set; exported for reference only.</param>
/// <param name="Unit">Short unit symbol for <see cref="SyncValueKind.Number"/> ("mm", "m²"), else empty.</param>
/// <param name="UnitTypeId">Revit's unit id (<c>ForgeTypeId.TypeId</c>) the numbers are in, else empty.</param>
public sealed record SyncColumn(string Name, bool IsType, SyncValueKind Kind, bool IsReadOnly, string Unit = "", string UnitTypeId = "")
{
    /// <summary>Identity of the column: a type and an instance parameter may share a name.</summary>
    public string Key => SyncKeys.Column(Name, IsType);

    /// <summary>The Excel header: "Width (Type) [mm]".</summary>
    public string Header => SyncKeys.Header(Name, IsType, Unit);
}

/// <summary>Whether a cell can be written.</summary>
public enum SyncCellState
{
    /// <summary>The element has the parameter and it can be set.</summary>
    Editable,

    /// <summary>The element has the parameter but Revit will not set it (formula, reporting, built-in).</summary>
    ReadOnly,

    /// <summary>The element does not have the parameter.</summary>
    Missing,
}

/// <summary>One value of one element.</summary>
/// <param name="Value">
/// <see cref="string"/> for Text, YesNo ("Yes"/"No") and ElementRef ("[id] name"); <see cref="double"/>
/// for Number; <see cref="long"/> for Integer; null when the parameter has no value or is missing.
/// </param>
/// <param name="State">Whether the cell can be written.</param>
public sealed record SyncCell(object? Value, SyncCellState State)
{
    /// <summary>A cell for a parameter the element does not have.</summary>
    public static SyncCell Missing { get; } = new(null, SyncCellState.Missing);
}

/// <summary>One element and its values, in column order.</summary>
/// <param name="UniqueId">Revit's UniqueId: the key that survives saves and worksharing.</param>
/// <param name="ElementId">ElementId value, for people (and for foreign sheets without a UniqueId).</param>
/// <param name="Category">Category name.</param>
/// <param name="Label">"Family: Type", or the element name.</param>
/// <param name="TypeId">The element's type id; -1 when it has none. Type parameters are written there.</param>
/// <param name="Cells">One cell per <see cref="SyncTable.Columns"/> entry.</param>
public sealed record SyncRow(string UniqueId, long ElementId, string Category, string Label, long TypeId, IReadOnlyList<SyncCell> Cells);

/// <summary>Elements and parameter values read from the model.</summary>
/// <param name="Source">What was read.</param>
/// <param name="ModelTitle">The model's title.</param>
/// <param name="Columns">Parameter columns.</param>
/// <param name="Rows">One row per element.</param>
public sealed record SyncTable(SyncSource Source, string ModelTitle, IReadOnlyList<SyncColumn> Columns, IReadOnlyList<SyncRow> Rows);

/// <summary>Builds column keys and headers, and reads headers back.</summary>
public static class SyncKeys
{
    /// <summary>Marks a type parameter in a header.</summary>
    public const string TypeSuffix = " (Type)";

    /// <summary>Column key of a parameter.</summary>
    public static string Column(string name, bool isType) => (isType ? "T:" : "I:") + name;

    /// <summary>The Excel header of a parameter column.</summary>
    public static string Header(string name, bool isType, string unit) =>
        name + (isType ? TypeSuffix : string.Empty) + (string.IsNullOrEmpty(unit) ? string.Empty : $" [{unit}]");

    /// <summary>
    /// Reads a header written by <see cref="Header"/> (or typed by hand): "Width (Type) [mm]" gives
    /// ("Width", true, "mm"); "Comments" gives ("Comments", null, "") because a hand-made sheet
    /// does not say whether it means the instance or the type parameter.
    /// </summary>
    public static (string Name, bool? IsType, string Unit) ParseHeader(string header)
    {
        var text = (header ?? string.Empty).Trim();
        var unit = string.Empty;
        if (text.EndsWith(']') && text.LastIndexOf(" [", StringComparison.Ordinal) is var open and > 0)
        {
            unit = text[(open + 2)..^1].Trim();
            text = text[..open].TrimEnd();
        }

        if (text.EndsWith(TypeSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return (text[..^TypeSuffix.Length].TrimEnd(), true, unit);
        }

        return (text, null, unit);
    }
}
