using AnonGee.Core.Settings;
using System.Globalization;
using AnonGee.Core.Bulk;
using AnonGee.Core.Columns;
using AnonGee.Core.Text;
using AnonGee.UI.Bulk;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Essentials.RotateColumn;

/// <summary>
/// Rotate Column: every column in the model is listed with its level and grid mark, so a search
/// for "Level 2" or "A-3" picks columns by level or grid. The ticked columns turn by one rule:
/// turn by an angle, set to an angle, or step row by row (the original tool's rule).
/// </summary>
/// <remarks>
/// The columns selected in Revit start ticked, so the one-off use stays one click. After Apply the
/// same columns stay ticked. All rules are <see cref="ColumnRotation"/> in Core.
/// </remarks>
public sealed partial class RotateColumnViewModel : BulkToolViewModel
{
    private static readonly HashSet<string> RuleProperties = [nameof(Mode), nameof(Angle)];

    private readonly IRotateColumnRepository _repository;
    private RotateColumnLoad? _load;
    private HashSet<long>? _keepTicked;
    private IReadOnlyList<ColumnTurn> _plan = [];

    /// <summary>Creates the view model. Call <see cref="BulkToolViewModel.LoadCommand"/> to fill it.</summary>
    public RotateColumnViewModel(IRotateColumnRepository repository, BulkKindPicker picker)
        : base("Rotate Column", picker) =>
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));

    /// <summary>The rule.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesAngle))]
    private RotationMode _mode = RotationMode.TurnBy;

    /// <summary>Degrees, as typed.</summary>
    [ObservableProperty]
    private string _angle = "90";

    /// <summary>False for Step, which works its angles out from the count.</summary>
    public bool UsesAngle => Mode != RotationMode.Step;

    /// <inheritdoc />
    protected override IReadOnlySet<string> PreviewProperties => RuleProperties;

    /// <inheritdoc />
    protected override string Verb => "rotate";

    /// <inheritdoc />
    protected override bool TickOnLoad(NamedItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return (_keepTicked ?? _load?.Selected)?.Contains(item.Id) == true;
    }

    /// <inheritdoc />
    protected override async Task<IReadOnlyList<NamedItem>> LoadItemsAsync(BulkKindInfo kind)
    {
        _load = null;
        _load = await _repository.LoadAsync().ConfigureAwait(true);
        return _load.Items;
    }

    /// <inheritdoc />
    protected override IReadOnlyList<PreviewRow> BuildPreview(IReadOnlyList<NamedItem> ticked)
    {
        ArgumentNullException.ThrowIfNull(ticked);
        _plan = [];
        if (_load is null || ticked.Count == 0)
        {
            return [];
        }

        var degrees = 0.0;
        if (UsesAngle && !double.TryParse(Angle, NumberStyles.Float, CultureInfo.CurrentCulture, out degrees))
        {
            throw new ArgumentException("Type the angle in degrees, such as 45 or -30.");
        }

        var load = _load;
        var states = ticked.Select(i => load.Columns[i.Id]).ToList();
        _plan = ColumnRotation.Plan(states, Mode, degrees);
        var turns = _plan.ToDictionary(t => t.Id);
        var names = ticked.ToDictionary(i => i.Id, i => i.Name);
        var rows = _plan.Select(t => new PreviewRow(t.Id, names[t.Id], Degrees(t.FromDegrees), Degrees(t.ToDegrees),
            t.IsUnchanged ? ChangeState.Unchanged : ChangeState.Change)).ToList();
        rows.AddRange(ticked.Where(i => !turns.ContainsKey(i.Id))
            .Select(i => new PreviewRow(i.Id, i.Name, string.Empty, string.Empty, ChangeState.Skip, "No location")));
        return rows;
    }

    /// <inheritdoc />
    protected override async Task<string> ApplyPlanAsync()
    {
        if (_load is null || _plan.Count == 0)
        {
            throw new InvalidOperationException("Nothing to rotate.");
        }

        _keepTicked = List.CheckedValues.ToHashSet();
        var summary = await _repository.ApplyAsync(_load.Document, _plan).ConfigureAwait(true);
        return summary.Describe("Rotated", "column", "pinned, grouped or constrained");
    }

    private static string Degrees(double value) =>
        string.Create(CultureInfo.CurrentCulture, $"{Math.Round(value, 2):0.##}°");

    /// <inheritdoc />
    protected override void WriteChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        choices.Set(nameof(Mode), Mode);
        choices.Set(nameof(Angle), Angle);
    }

    /// <inheritdoc />
    protected override void ReadChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        Mode = choices.Choice(nameof(Mode), RotationMode.TurnBy);
        Angle = choices.Text(nameof(Angle), "90");
    }
}
