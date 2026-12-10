using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AnonGee.Core.Filters;

/// <summary>
/// The JSON shape of a rule and a rule file, identical to the one the pyRevit tool wrote so
/// files move freely between the two.
/// </summary>
/// <remarks>
/// Reading is forgiving, writing is exact: a reader takes what it recognises and ignores the
/// rest, so a file written by a later build still loads, and nothing here throws on bad input:
/// a rules file somebody edited by hand must not take the window down with it.
/// </remarks>
public static class FilterRuleJson
{
    /// <summary>The schema number written into every file. Not a gate.</summary>
    public const int Schema = 1;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>A rule as a JSON object (keys sorted, as the Python tool wrote them; no source).</summary>
    public static JsonObject ToJson(FilterRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var conditions = new JsonArray();
        foreach (var c in rule.Conditions)
        {
            conditions.Add(new JsonObject
            {
                ["filterable"] = c.Filterable,
                ["operator"] = c.Operator,
                ["parameter"] = c.Parameter,
                ["unit"] = c.Unit,
                ["value"] = ValueToJson(c.Value),
            });
        }

        return new JsonObject
        {
            ["categories"] = new JsonArray(rule.Categories.Select(c => (JsonNode?)JsonValue.Create(c)).ToArray()),
            ["conditions"] = conditions,
            ["family"] = rule.Family,
            ["id"] = rule.Id,
            ["match"] = rule.Match,
            ["name"] = rule.Name,
            ["order"] = rule.Order,
            ["type"] = rule.TypeName,
        };
    }

    /// <summary>A rule from a JSON object.</summary>
    /// <exception cref="FormatException">The node is not an object, or its order is not a number.</exception>
    public static FilterRule RuleFromJson(JsonNode? node, string source = "")
    {
        if (node is not JsonObject data)
        {
            throw new FormatException("a rule must be an object");
        }

        var conditions = data["conditions"] is JsonArray list
            ? list.OfType<JsonObject>().Select(ConditionFromJson).ToList()
            : [];
        var categories = data["categories"] is JsonArray cats
            ? cats.Select(c => Text(c)).ToList()
            : [];
        return new FilterRule(
            name: Text(data["name"]),
            categories: categories,
            family: Text(data["family"]),
            typeName: Text(data["type"]),
            match: Text(data["match"]),
            conditions: conditions,
            id: Text(data["id"]),
            order: Order(data["order"]),
            source: source);
    }

    /// <summary>A rule list from a JSON array, skipping anything unreadable, sorted by each rule's own order.</summary>
    /// <remarks>
    /// One corrupt entry in a hand-edited file must not cost the user the other nine. Order
    /// comes from each rule's "order", not from the list, so a file written by a build that
    /// sorted differently still restores the order the user arranged.
    /// </remarks>
    public static FilterRuleSet SetFromJson(JsonNode? rules, string source = "")
    {
        var built = new List<FilterRule>();
        if (rules is JsonArray list)
        {
            foreach (var row in list)
            {
                try
                {
                    built.Add(RuleFromJson(row, source));
                }
                catch (FormatException)
                {
                    // Skipped on purpose; see remarks.
                }
            }
        }

        return new FilterRuleSet(built.OrderBy(r => r.Order));
    }

    /// <summary>The whole file: schema, writing version, rules.</summary>
    public static string FileText(IEnumerable<FilterRule> rules, string version)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var payload = new JsonObject
        {
            ["rules"] = new JsonArray(rules.Select(r => (JsonNode?)ToJson(r)).ToArray()),
            ["schema"] = Schema,
            ["version"] = version,
        };
        return payload.ToJsonString(Indented);
    }

    /// <summary>Parses <paramref name="text"/> as a JSON object, or null for anything at all wrong.</summary>
    public static JsonObject? ParseObject(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static FilterCondition ConditionFromJson(JsonObject data) =>
        new(
            Text(data["parameter"]),
            data.ContainsKey("operator") ? Text(data["operator"]) : "equals",
            ValueFromJson(data["value"]),
            Text(data["unit"]),
            data["filterable"] is not JsonValue f || !f.TryGetValue<bool>(out var flag) || flag);

    private static JsonNode? ValueToJson(object? value) => value switch
    {
        null => null,
        string s => JsonValue.Create(s),
        bool b => JsonValue.Create(b),
        long l => JsonValue.Create(l),
        int i => JsonValue.Create(i),
        double d => JsonValue.Create(d),
        IReadOnlyList<object?> list => new JsonArray(list.Select(ValueToJson).ToArray()),
        _ => JsonValue.Create(PyText.Str(value)),
    };

    private static object? ValueFromJson(JsonNode? node)
    {
        switch (node)
        {
            case null:
                return null;
            case JsonArray list:
                return list.Select(ValueFromJson).ToArray();
            case JsonValue value:
                return value.GetValueKind() switch
                {
                    JsonValueKind.String => value.GetValue<string>(),
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Number => NumberFromJson(value),
                    _ => null,
                };
            default:
                return null; // An object where a value should be: not something a rule can mean.
        }
    }

    // A parsed file holds JsonElement numbers; a node built in memory holds the CLR value it
    // was made from, which only converts to its own type. Both end as long or double.
    private static object NumberFromJson(JsonValue value)
    {
        if (value.TryGetValue<long>(out var whole)) return whole;
        if (value.TryGetValue<int>(out var small)) return (long)small;
        if (value.TryGetValue<double>(out var real)) return real;
        if (value.TryGetValue<float>(out var single)) return (double)single;
        if (value.TryGetValue<decimal>(out var exact)) return (double)exact;
        var text = value.ToJsonString();
        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static string? Text(JsonNode? node)
    {
        var value = ValueFromJson(node);
        return value is null ? null : PyText.Str(value);
    }

    private static int Order(JsonNode? node)
    {
        switch (ValueFromJson(node))
        {
            case null:
                return 0;
            case long l:
                return (int)Math.Clamp(l, int.MinValue, int.MaxValue);
            case double d:
                return (int)Math.Truncate(d);
            case bool b:
                return b ? 1 : 0;
            case string s when int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed):
                return parsed;
            default:
                throw new FormatException("a rule's order must be a number");
        }
    }
}
