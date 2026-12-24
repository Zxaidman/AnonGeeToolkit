namespace AnonGee.Core.ColumnWall;

/// <summary>
/// The two elements Convert Column swaps between: a Structural Column (a loadable family
/// instance in <c>OST_StructuralColumns</c>) and a Basic Wall (a <c>Wall</c> system element).
/// Revit offers no Change Type between them, so a swap rebuilds the element.
/// </summary>
public enum ColumnWallKind
{
    /// <summary>Structural column (Structural Columns category).</summary>
    Column,

    /// <summary>Basic wall (Walls category).</summary>
    Wall,
}

/// <summary>Names and conversions of <see cref="ColumnWallKind"/>.</summary>
public static class ColumnWallKinds
{
    /// <summary>The kind a swap produces.</summary>
    public static ColumnWallKind Opposite(this ColumnWallKind kind) => kind == ColumnWallKind.Column ? ColumnWallKind.Wall : ColumnWallKind.Column;

    /// <summary>"Structural Column" or "Structural Wall".</summary>
    public static string DisplayName(this ColumnWallKind kind) => kind == ColumnWallKind.Column ? "Structural Column" : "Structural Wall";

    /// <summary>"Column" or "Wall", for compact rows.</summary>
    public static string ShortName(this ColumnWallKind kind) => kind == ColumnWallKind.Column ? "Column" : "Wall";
}
