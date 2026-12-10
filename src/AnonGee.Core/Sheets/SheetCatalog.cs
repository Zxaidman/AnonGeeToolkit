namespace AnonGee.Core.Sheets;

/// <summary>A title block type in the model.</summary>
/// <param name="Id">Type id.</param>
/// <param name="Family">Family name.</param>
/// <param name="Type">Type name.</param>
public sealed record TitleBlockType(long Id, string Family, string Type)
{
    /// <summary>"Family : Type", the way Revit's type selector writes it.</summary>
    public string DisplayName => $"{Family} : {Type}";
}

/// <summary>What kind of thing a placeable view is; decides how it goes on a sheet.</summary>
public enum PlaceableKind
{
    /// <summary>A plan, section, elevation, 3D or drafting view: one sheet only, placed as a viewport.</summary>
    View,

    /// <summary>A legend: any number of sheets, placed as a viewport.</summary>
    Legend,

    /// <summary>A schedule: any number of sheets, placed as a schedule instance.</summary>
    Schedule,
}

/// <summary>A view that could go on a sheet.</summary>
/// <param name="Id">View id.</param>
/// <param name="Name">View name.</param>
/// <param name="TypeLabel">Revit's view type label ("Floor Plan", "Section"), used to tell same-named views apart.</param>
/// <param name="Kind">How it is placed.</param>
/// <param name="OnSheet">Number of the sheet it is on today, or null. Legends and schedules report null.</param>
public sealed record PlaceableView(long Id, string Name, string TypeLabel, PlaceableKind Kind, string? OnSheet)
{
    /// <summary>"Floor Plan: Level 1", the unambiguous way to write the view in the workbook.</summary>
    public string QualifiedName => $"{TypeLabel}: {Name}";

    /// <summary>True for legends and schedules, which may sit on many sheets.</summary>
    public bool CanRepeat => Kind is PlaceableKind.Legend or PlaceableKind.Schedule;
}

/// <summary>A sheet in the model, with the values the sheet list can change.</summary>
/// <param name="Id">Sheet id.</param>
/// <param name="Number">Sheet number.</param>
/// <param name="Name">Sheet name.</param>
/// <param name="TitleBlockTypeId">Type of its (first) title block, or null when it has none.</param>
/// <param name="ViewIds">The views, legends and schedules on it, in placement order.</param>
/// <param name="Values">Parameter values as shown in Revit, from the sheet and its title block, by name.</param>
public sealed record ExistingSheet(
    long Id,
    string Number,
    string Name,
    long? TitleBlockTypeId,
    IReadOnlyList<long> ViewIds,
    IReadOnlyDictionary<string, string> Values);

/// <summary>
/// Everything the planner needs to know about the model, captured once in Revit's API context
/// and then used off it. Plain data only.
/// </summary>
public sealed class SheetCatalog
{
    private readonly Dictionary<string, ExistingSheet> _sheetsByNumber;
    private readonly ILookup<string, PlaceableView> _viewsByName;
    private readonly Dictionary<string, PlaceableView> _viewsByQualifiedName;
    private readonly Dictionary<long, PlaceableView> _viewsById;

    /// <summary>Creates the catalog.</summary>
    /// <param name="sheets">Every sheet (placeholders included: their numbers are taken).</param>
    /// <param name="titleBlocks">Every title block type.</param>
    /// <param name="views">Every view, legend and schedule that could go on a sheet (no templates, no sheets).</param>
    /// <param name="parameterNames">Parameter names that exist on sheets or title block instances.</param>
    public SheetCatalog(
        IReadOnlyList<ExistingSheet> sheets,
        IReadOnlyList<TitleBlockType> titleBlocks,
        IReadOnlyList<PlaceableView> views,
        IEnumerable<string> parameterNames)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(titleBlocks);
        ArgumentNullException.ThrowIfNull(views);
        ArgumentNullException.ThrowIfNull(parameterNames);

        Sheets = sheets;
        TitleBlocks = titleBlocks;
        Views = views;
        ParameterNames = parameterNames.ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Revit keeps sheet numbers unique, case-insensitively.
        _sheetsByNumber = new Dictionary<string, ExistingSheet>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in sheets)
        {
            _sheetsByNumber.TryAdd(sheet.Number, sheet);
        }

        _viewsByName = views.ToLookup(v => v.Name, StringComparer.OrdinalIgnoreCase);
        _viewsById = views.GroupBy(v => v.Id).ToDictionary(g => g.Key, g => g.First());
        _viewsByQualifiedName = new Dictionary<string, PlaceableView>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in views)
        {
            _viewsByQualifiedName.TryAdd(view.QualifiedName, view);
        }
    }

    /// <summary>Every sheet.</summary>
    public IReadOnlyList<ExistingSheet> Sheets { get; }

    /// <summary>Every title block type.</summary>
    public IReadOnlyList<TitleBlockType> TitleBlocks { get; }

    /// <summary>Every view that could go on a sheet.</summary>
    public IReadOnlyList<PlaceableView> Views { get; }

    /// <summary>Parameter names found on sheets and title blocks (case-insensitive).</summary>
    public IReadOnlySet<string> ParameterNames { get; }

    /// <summary>An empty catalog, before the model is read.</summary>
    public static SheetCatalog Empty { get; } = new([], [], [], []);

    /// <summary>The sheet numbered <paramref name="number"/>, or null.</summary>
    public ExistingSheet? FindSheet(string number) => _sheetsByNumber.GetValueOrDefault(number);

    /// <summary>
    /// Finds a title block from what a user wrote: "Family : Type", "Family: Type", a type name
    /// that only one family has, or a family that has only one type.
    /// </summary>
    /// <returns>The type, or null with the reason in <paramref name="problem"/>.</returns>
    public TitleBlockType? FindTitleBlock(string text, out string? problem)
    {
        problem = null;
        var wanted = (text ?? string.Empty).Trim();
        if (wanted.Length == 0)
        {
            problem = "no title block given";
            return null;
        }

        var separator = wanted.IndexOf(':', StringComparison.Ordinal);
        if (separator > 0)
        {
            var family = wanted[..separator].Trim();
            var type = wanted[(separator + 1)..].Trim();
            var exact = TitleBlocks.FirstOrDefault(t =>
                t.Family.Equals(family, StringComparison.OrdinalIgnoreCase) && t.Type.Equals(type, StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
            {
                return exact;
            }
        }

        var byType = TitleBlocks.Where(t => t.Type.Equals(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byType.Count == 1)
        {
            return byType[0];
        }

        var byFamily = TitleBlocks.Where(t => t.Family.Equals(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byFamily.Count == 1)
        {
            return byFamily[0];
        }

        problem = byType.Count > 1 || byFamily.Count > 1
            ? $"title block \"{wanted}\" matches several types; write it as \"Family : Type\""
            : $"title block \"{wanted}\" is not loaded in this model";
        return null;
    }

    /// <summary>Every view named <paramref name="name"/> (case-insensitive).</summary>
    public IEnumerable<PlaceableView> ViewsNamed(string name) => _viewsByName[(name ?? string.Empty).Trim()];

    /// <summary>
    /// How the sheet list writes <paramref name="view"/>: its name, or "View type: name" when
    /// another view has the same name, so the export reads back to the same view.
    /// </summary>
    public string WrittenName(PlaceableView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return _viewsByName[view.Name].Skip(1).Any() ? view.QualifiedName : view.Name;
    }

    /// <summary>The view with id <paramref name="id"/>, or null.</summary>
    public PlaceableView? ViewById(long id) => _viewsById.GetValueOrDefault(id);

    /// <summary>Finds a view by "View type: name", or by name when only one view has it.</summary>
    /// <returns>The view, or null with the reason in <paramref name="problem"/>.</returns>
    public PlaceableView? FindView(string text, out string? problem)
    {
        problem = null;
        var wanted = (text ?? string.Empty).Trim();
        if (_viewsByQualifiedName.TryGetValue(wanted, out var qualified))
        {
            return qualified;
        }

        var byName = _viewsByName[wanted].ToList();
        if (byName.Count == 1)
        {
            return byName[0];
        }

        problem = byName.Count > 1
            ? $"several views are named \"{wanted}\"; write e.g. \"{byName[0].QualifiedName}\""
            : $"view \"{wanted}\" not found";
        return null;
    }
}
