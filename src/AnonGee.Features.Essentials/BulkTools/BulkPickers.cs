using AnonGee.Core.Bulk;
using AnonGee.Core.Settings;
using AnonGee.Revit.Bulk;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>The element-type drop-downs of Bulk Rename and Bulk Delete.</summary>
public static class BulkPickers
{
    /// <summary>
    /// Settings key of the usage counts. Bulk Rename and Bulk Delete share it, as they did in
    /// 3.0.0-alpha, so existing counts keep ranking both drop-downs.
    /// </summary>
    public const string SettingsKey = "BulkTools";

    /// <summary>The kinds a BIM coordinator renames most, shown first until the user's own use says otherwise.</summary>
    public static IReadOnlyList<string> Defaults { get; } = [BulkKinds.Views, BulkKinds.Sheets, BulkKinds.FamilyTypes];

    /// <summary>A picker over the kinds that support <paramref name="capability"/>.</summary>
    public static BulkKindPicker For(ISettingsStore settings, IBulkKindRegistry kinds, BulkCapabilities capability)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        return new BulkKindPicker(settings, SettingsKey, kinds.Kinds(capability), Defaults);
    }
}
