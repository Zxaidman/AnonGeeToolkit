using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Annotation.TagAnnotate;

/// <summary>One row of the Tag tab: a category in the view, its counts and the tag type to use.</summary>
public sealed partial class CategoryRow : ObservableObject
{
    /// <summary>Creates the row; ticked when it has untagged elements and a tag type to use.</summary>
    public CategoryRow(CategoryCoverage coverage)
    {
        Coverage = coverage ?? throw new ArgumentNullException(nameof(coverage));
        _selectedTagType = coverage.TagTypes.Count > 0 ? coverage.TagTypes[0] : null;
        _isChecked = CanTag;
    }

    /// <summary>The counts from the model.</summary>
    public CategoryCoverage Coverage { get; }

    /// <summary>Category name.</summary>
    public string Name => Coverage.Name;

    /// <summary>Untagged elements in the view.</summary>
    public int Untagged => Coverage.Untagged;

    /// <summary>Elements in the view.</summary>
    public int Total => Coverage.Total;

    /// <summary>Loaded tag types, Revit's default first.</summary>
    public IReadOnlyList<TagTypeOption> TagTypes => Coverage.TagTypes;

    /// <summary>True when there is something to tag and a tag to tag it with.</summary>
    public bool CanTag => Coverage.Untagged > 0 && Coverage.TagTypes.Count > 0;

    /// <summary>"No tag loaded", "All tagged" or "Ready", shown as a tag chip.</summary>
    public string State => Coverage.TagTypes.Count == 0 ? "No tag loaded" : Coverage.Untagged == 0 ? "All tagged" : "Ready";

    /// <summary>True when the state is a problem the user must fix in Revit (load a tag family).</summary>
    public bool IsWarning => Coverage.TagTypes.Count == 0 && Coverage.Untagged > 0;

    /// <summary>Tag this category.</summary>
    [ObservableProperty]
    private bool _isChecked;

    /// <summary>The tag type to place.</summary>
    [ObservableProperty]
    private TagTypeOption? _selectedTagType;

    partial void OnIsCheckedChanged(bool value)
    {
        if (value && !CanTag)
        {
            IsChecked = false; // Nothing to tag, or no tag family: the tick can't do anything.
        }
    }
}
