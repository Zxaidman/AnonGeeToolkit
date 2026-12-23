using AnonGee.Core.Settings;
using AnonGee.Core.Bulk;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Bulk;
using AnonGee.UI.Status;

namespace AnonGee.Features.Bulk.Shared;

/// <summary>
/// Base of the rule-driven Bulk tools: "when Level is Level 1 → Workset Architecture". The
/// first rule that matches an element wins; the preview lists every ticked element, matched or not.
/// </summary>
/// <remarks>
/// Element facts are read from the model once per set of parameter fields the rules use, so
/// typing a value or changing a target rebuilds the preview without calling Revit. A new field
/// name waits <see cref="FieldReadDelay"/> after the last keystroke before it is read.
/// </remarks>
public abstract class RuleAssignViewModel : BulkToolViewModel
{
    /// <summary>Pause after the last change of a rule field before its values are read from the model.</summary>
    public static readonly TimeSpan FieldReadDelay = TimeSpan.FromMilliseconds(400);

    private static readonly HashSet<string> BuiltInFields =
        new([ElementFacts.NameField, ElementFacts.CategoryField, ElementFacts.LevelField], StringComparer.OrdinalIgnoreCase);

    private readonly IRuleAssignReader _reader;
    private readonly Dictionary<long, ElementFacts> _facts = [];
    private AssignLoad? _load;
    private string? _factsKey;
    private int _factsRequest;

    /// <summary>Creates the view model. Call <see cref="BulkToolViewModel.LoadCommand"/> to fill it.</summary>
    protected RuleAssignViewModel(string title, BulkKindPicker picker, IRuleAssignReader reader)
        : base(title, picker)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        Rules.Changed += OnRulesChanged;
    }

    /// <summary>The rule rows.</summary>
    public BulkRuleList Rules { get; } = new();

    /// <summary>The assignments the preview shows as changes; what Apply runs.</summary>
    protected IReadOnlyList<AssignStep> Steps { get; private set; } = [];

    /// <summary>The model the list came from.</summary>
    /// <exception cref="System.InvalidOperationException">Nothing is loaded yet.</exception>
    protected DocumentKey Document => _load?.Document ?? throw new InvalidOperationException("Nothing is loaded yet.");

    /// <inheritdoc />
    protected override async Task<IReadOnlyList<NamedItem>> LoadItemsAsync(BulkKindInfo kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        _load = null;
        _load = await _reader.LoadAsync(kind.Key).ConfigureAwait(true);
        Rules.Targets = _load.Targets.Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        _factsKey = null;
        return _load.Items;
    }

    /// <inheritdoc />
    protected override Task OnItemsLoadedAsync() => ReadFactsAsync();

    /// <inheritdoc />
    protected override IReadOnlyList<PreviewRow> BuildPreview(IReadOnlyList<NamedItem> ticked)
    {
        ArgumentNullException.ThrowIfNull(ticked);
        Steps = [];
        if (_load is null || ticked.Count == 0)
        {
            return [];
        }

        var load = _load;
        var byName = load.Targets
            .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
        var rules = Rules.ToRules<long>(name => byName.TryGetValue(name, out var id) ? id : null, out var unknown);
        if (unknown.Count > 0)
        {
            throw new ArgumentException($"Not in this model: {string.Join(", ", unknown)}.");
        }

        if (rules.Count == 0)
        {
            throw new ArgumentException("Pick what each rule assigns (right of the arrow).");
        }

        // An element whose facts are not read yet still matches name-only and catch-all rules.
        var facts = ticked.Select(i => _facts.TryGetValue(i.Id, out var f)
            ? f
            : new ElementFacts(i.Id, i.Name, string.Empty, string.Empty, new Dictionary<string, string>())).ToList();
        var matches = RuleSet.Match(facts, rules);

        string Current(ElementFacts f) => load.Current.TryGetValue(f.Id, out var c) ? c.Text : string.Empty;
        bool AlreadyThere(RuleMatch<long> m) => load.Current.TryGetValue(m.Facts.Id, out var c) && c.TargetIds.Contains(m.Rule.Target);

        Steps = matches.Where(m => !AlreadyThere(m)).Select(m => new AssignStep(m.Facts.Id, m.Rule.Target, m.Rule.TargetName)).ToList();

        // Show the list's name ("Basic Wall: Generic 200"), not the element's own (the type name).
        var names = ticked.ToDictionary(i => i.Id, i => i.Name);
        return RuleSet.Preview(matches, Current, AlreadyThere)
            .Concat(RuleSet.Unmatched(facts, matches, Current))
            .Select(r => names.TryGetValue(r.Id, out var name) ? r with { Name = name } : r)
            .ToList();
    }

    /// <inheritdoc />
    protected override void WriteChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        choices.SetList(nameof(Rules), Rules.ToLines());
    }

    /// <inheritdoc />
    protected override void ReadChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        Rules.Load(choices.List(nameof(Rules)));
    }

    private async void OnRulesChanged(object? sender, EventArgs e)
    {
        if (Key() == _factsKey)
        {
            RefreshPreview();
            return;
        }

        // Wait for typing to stop; only the newest request reads.
        var request = ++_factsRequest;
        await Task.Delay(FieldReadDelay).ConfigureAwait(true);
        if (request == _factsRequest)
        {
            await RunAsync(async () =>
            {
                await ReadFactsAsync().ConfigureAwait(true);
                return StatusMessage.Info("Rule fields read from the model");
            }).ConfigureAwait(true); // RunAsync catches everything; async void is safe here.
        }
    }

    private string Key() => string.Join('|', Rules.ParameterFields(BuiltInFields).Order(StringComparer.OrdinalIgnoreCase));

    private async Task ReadFactsAsync()
    {
        _facts.Clear();
        var key = Key();
        if (_load is { Items.Count: > 0 } load)
        {
            var facts = await _reader.FactsAsync(load.Document, load.Items.Select(i => i.Id).ToList(), Rules.ParameterFields(BuiltInFields))
                .ConfigureAwait(true);
            foreach (var f in facts)
            {
                _facts[f.Id] = f;
            }
        }

        _factsKey = key;
        RefreshPreview();
    }
}
