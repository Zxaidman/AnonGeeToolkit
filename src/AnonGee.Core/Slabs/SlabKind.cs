namespace AnonGee.Core.Slabs;

/// <summary>
/// The two sketch-based slab families Revit keeps apart: Floors (<c>OST_Floors</c>) and
/// Foundation Slabs (<c>OST_StructuralFoundation</c>). Both are <c>Floor</c> elements with
/// <c>FloorType</c> types, but neither the Type Selector nor <c>ChangeTypeId</c> crosses between them.
/// </summary>
public enum SlabKind
{
    /// <summary>Structural floor (Floors category).</summary>
    Floor,

    /// <summary>Foundation slab (Structural Foundations category).</summary>
    Foundation,
}

/// <summary>Names and conversions of <see cref="SlabKind"/>.</summary>
public static class SlabKinds
{
    /// <summary>The kind a conversion produces.</summary>
    public static SlabKind Opposite(this SlabKind kind) => kind == SlabKind.Floor ? SlabKind.Foundation : SlabKind.Floor;

    /// <summary>"Structural Floor" or "Foundation Slab".</summary>
    public static string DisplayName(this SlabKind kind) => kind == SlabKind.Floor ? "Structural Floor" : "Foundation Slab";

    /// <summary>"Floor" or "Foundation", for compact rows.</summary>
    public static string ShortName(this SlabKind kind) => kind == SlabKind.Floor ? "Floor" : "Foundation";
}
