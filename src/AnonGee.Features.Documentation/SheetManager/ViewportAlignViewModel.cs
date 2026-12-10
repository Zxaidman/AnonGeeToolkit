using System.Collections.ObjectModel;
using System.ComponentModel;
using AnonGee.Core.Sheets;
using AnonGee.UI.Lists;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Documentation.SheetManager;

/// <summary>
/// The "Align viewports" tab: pick a reference viewport and an anchor; every other sheet with a
/// viewport of the same view type is listed, ticked, with the viewport that will move.
/// Aligning is run by <see cref="SheetManagerViewModel"/>.
/// </summary>
public sealed partial class ViewportAlignViewModel : ObservableObject
{
    private IReadOnlyList<SheetViewports> _sheets = [];

    /// <summary>Creates the tab and keeps the target count current.</summary>
    public ViewportAlignViewModel() => Targets.CheckedChanged += (_, _) => OnPropertyChanged(nameof(CanAlign));

    /// <summary>Sheets that have at least one viewport.</summary>
    public ObservableCollection<SheetViewports> Sheets { get; } = [];

    /// <summary>Viewports on the reference sheet.</summary>
    public ObservableCollection<ViewportInfo> ReferenceViewports { get; } = [];

    /// <summary>Target viewports, one per sheet, by viewport id.</summary>
    public CheckList<long> Targets { get; } = new();

    /// <summary>The sheet the reference viewport is on.</summary>
    [ObservableProperty]
    private SheetViewports? _referenceSheet;

    /// <summary>The viewport the others are lined up with.</summary>
    [ObservableProperty]
    private ViewportInfo? _referenceViewport;

    /// <summary>The point that is made to match.</summary>
    [ObservableProperty]
    private ViewportAnchor _anchor = ViewportAnchor.ModelOrigin;

    /// <summary>"Aligns the model origin: grids line up on every sheet."</summary>
    [ObservableProperty]
    private string _anchorHint = AnchorText(ViewportAnchor.ModelOrigin);

    /// <summary>True when there is a reference and at least one ticked target.</summary>
    public bool CanAlign => ReferenceViewport is not null && Targets.CheckedCount > 0
        && (Anchor != ViewportAnchor.ModelOrigin || ReferenceViewport.ModelOrigin is not null);

    /// <summary>Takes fresh sheets from the model, keeping the reference when it still exists.</summary>
    public void SetSheets(IReadOnlyList<SheetViewports> sheets)
    {
        _sheets = sheets ?? throw new ArgumentNullException(nameof(sheets));
        var keepSheet = ReferenceSheet?.Id;
        var keepViewport = ReferenceViewport?.Id;

        Sheets.Clear();
        foreach (var sheet in sheets.Where(s => s.Viewports.Count > 0))
        {
            Sheets.Add(sheet);
        }

        ReferenceSheet = Sheets.FirstOrDefault(s => s.Id == keepSheet) ?? (Sheets.Count > 0 ? Sheets[0] : null);
        ReferenceViewport = ReferenceViewports.FirstOrDefault(v => v.Id == keepViewport) ?? ReferenceViewport;
        RefreshTargets();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        switch (e.PropertyName)
        {
            case nameof(ReferenceSheet):
                ReferenceViewports.Clear();
                foreach (var viewport in ReferenceSheet?.Viewports ?? [])
                {
                    ReferenceViewports.Add(viewport);
                }

                // The largest viewport is usually the plan people line up.
                ReferenceViewport = ReferenceViewports.OrderByDescending(v => v.Box.Area).FirstOrDefault();
                break;
            case nameof(ReferenceViewport):
                RefreshTargets();
                break;
            case nameof(Anchor):
                AnchorHint = AnchorText(Anchor);
                OnPropertyChanged(nameof(CanAlign));
                break;
        }
    }

    private void RefreshTargets()
    {
        var reference = ReferenceViewport;
        var rows = new List<SelectableItem<long>>();
        if (reference is not null)
        {
            foreach (var sheet in _sheets.Where(s => s.Id != reference.SheetId))
            {
                if (ViewportAlignment.Match(reference, sheet.Viewports) is ViewportInfo match)
                {
                    rows.Add(new SelectableItem<long>(match.Id, sheet.Label, match.Label, isChecked: true));
                }
            }
        }

        Targets.SearchText = string.Empty;
        Targets.Reset(rows, keepOrder: true);
        OnPropertyChanged(nameof(CanAlign));
    }

    private static string AnchorText(ViewportAnchor anchor) => anchor switch
    {
        ViewportAnchor.ModelOrigin => "Matches the model origin, so grids and levels sit at the same place on every sheet. Use for plans of the same scale.",
        ViewportAnchor.Centre => "Matches the centre of each viewport box.",
        ViewportAnchor.TopLeft => "Matches the top-left corner of each viewport box.",
        ViewportAnchor.BottomLeft => "Matches the bottom-left corner of each viewport box.",
        _ => string.Empty,
    };
}
