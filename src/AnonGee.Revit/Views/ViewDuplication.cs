using AnonGee.Core.Bulk.Duplicate;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Views;

/// <summary>
/// Duplicates views, view templates and sheets the way Revit's own Duplicate View and
/// Duplicate Sheet commands do. Shared by Bulk Duplicate and Sheet Manager. Revit thread, inside a transaction.
/// </summary>
public static class ViewDuplication
{
    /// <summary>Revit's option for <paramref name="mode"/> on a view.</summary>
    public static ViewDuplicateOption ViewOption(DuplicateMode mode) => mode switch
    {
        DuplicateMode.WithDetailing => ViewDuplicateOption.WithDetailing,
        DuplicateMode.AsDependent => ViewDuplicateOption.AsDependent,
        _ => ViewDuplicateOption.Duplicate,
    };

    /// <summary>
    /// Revit's option for <paramref name="mode"/> on a sheet: Duplicate copies the sheet and its
    /// own annotation; With detailing also copies its views with their detailing; As dependent
    /// places dependent copies of its views.
    /// </summary>
    public static SheetDuplicateOption SheetOption(DuplicateMode mode) => mode switch
    {
        DuplicateMode.WithDetailing => SheetDuplicateOption.DuplicateSheetWithViewsAndDetailing,
        DuplicateMode.AsDependent => SheetDuplicateOption.DuplicateSheetWithViewsAsDependent,
        _ => SheetDuplicateOption.DuplicateSheetWithDetailing,
    };

    /// <summary>Why <paramref name="view"/> cannot be duplicated in <paramref name="mode"/>, or null when it can.</summary>
    public static string? WhyNot(View view, DuplicateMode mode)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view switch
        {
            ViewSheet sheet => sheet.CanBeDuplicated(SheetOption(mode)) ? null : "Revit cannot duplicate this sheet that way",
            { IsTemplate: true } => mode == DuplicateMode.Duplicate ? null : "Templates only duplicate as a plain copy",
            _ => view.CanViewBeDuplicated(ViewOption(mode)) ? null : mode switch
            {
                DuplicateMode.AsDependent => "This view type cannot have dependent views",
                DuplicateMode.WithDetailing => "This view type cannot be duplicated with detailing",
                _ => "This view type cannot be duplicated",
            },
        };
    }

    /// <summary>Duplicates <paramref name="view"/> (or sheet, or template) and names the copy <paramref name="newName"/>.</summary>
    /// <returns>The new view's id.</returns>
    /// <exception cref="System.InvalidOperationException">Revit cannot duplicate it in this mode (<see cref="WhyNot"/>).</exception>
    public static ElementId Duplicate(View view, DuplicateMode mode, string newName)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);
        if (WhyNot(view, mode) is { } reason)
        {
            throw new InvalidOperationException(reason);
        }

        var document = view.Document;
        var copyId = view switch
        {
            ViewSheet sheet => sheet.Duplicate(SheetOption(mode)),
            // View.Duplicate refuses templates; copying the element in place is Revit's own way.
            { IsTemplate: true } => ElementTransformUtils.CopyElements(document, [view.Id], XYZ.Zero).Single(),
            _ => view.Duplicate(ViewOption(mode)),
        };

        if (document.GetElement(copyId) is View copy)
        {
            copy.Name = newName;
        }

        return copyId;
    }
}
