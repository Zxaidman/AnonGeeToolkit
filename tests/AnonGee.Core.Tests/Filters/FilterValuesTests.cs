using AnonGee.Core.Filters;

namespace AnonGee.Core.Tests.Filters;

// Ported from tests/test_filterrules.py (ParseNumberTests, UnitTests, OperatorTests).
public class FilterValuesTests
{
    [Theory]
    [InlineData("100", 100.0, "")]
    [InlineData("100.5", 100.5, "")]
    [InlineData("-3.5", -3.5, "")]
    [InlineData("  100  ", 100.0, "")]
    [InlineData("100 m2", 100.0, "m2")]
    [InlineData("3000mm", 3000.0, "mm")]
    [InlineData("100 m²", 100.0, "m2")]
    [InlineData("100 sqm", 100.0, "m2")]
    [InlineData("100 sq m", 100.0, "m2")]
    [InlineData("100 sq.m", 100.0, "m2")]
    [InlineData("100 SQ M", 100.0, "m2")]
    [InlineData("3000 MM", 3000.0, "mm")]
    [InlineData("1e3", 1000.0, "")]
    public void A_number_and_its_unit_are_read(string text, double number, string unit) =>
        Assert.Equal(new ParsedNumber(number, unit), FilterValues.ParseNumber(text));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("wall")]
    [InlineData("mm")]
    public void Text_that_is_not_a_number_is_not_one(string? text) => Assert.Null(FilterValues.ParseNumber(text));

    [Theory]
    [InlineData("1,000")]
    [InlineData("1,5")]
    public void A_comma_is_refused_rather_than_guessed(string text) => Assert.Null(FilterValues.ParseNumber(text));

    [Fact]
    public void An_unknown_unit_is_kept_so_the_caller_can_complain()
    {
        Assert.Equal(new ParsedNumber(100.0, "furlongs"), FilterValues.ParseNumber("100 furlongs"));
        Assert.False(FilterValues.IsKnownUnit("furlongs"));
    }

    [Theory]
    [InlineData(1.0, "m", 3.280839895)]
    [InlineData(3000.0, "mm", 9.842519685)]
    [InlineData(100.0, "m2", 1076.391041671)]
    [InlineData(1.0, "m3", 35.314666721)]
    [InlineData(180.0, "deg", 3.14159265)]
    [InlineData(10.0, "ft", 10.0)]
    [InlineData(100.0, "", 100.0)]
    public void Units_convert_into_revits_internal_ones(double number, string unit, double expected) =>
        Assert.Equal(expected, FilterValues.ToInternal(number, unit), 6);

    [Fact]
    public void An_unknown_unit_throws_rather_than_guessing() =>
        Assert.Throws<FormatException>(() => FilterValues.ToInternal(1.0, "furlongs"));

    [Fact]
    public void Every_known_unit_converts()
    {
        foreach (var unit in FilterValues.KnownUnits)
        {
            Assert.True(FilterValues.ToInternal(1.0, unit) > 0, unit);
        }
    }

    [Fact]
    public void Every_operator_is_described()
    {
        foreach (var key in FilterValues.Operators)
        {
            Assert.NotEmpty(FilterValues.OperatorLabel(key));
            Assert.Equal(key, FilterValues.OperatorFromLabel(FilterValues.OperatorLabel(key)));
        }
    }

    [Fact]
    public void Text_comparisons_ignore_case()
    {
        Assert.True(FilterValues.Compare("Basic Wall", "equals", "basic wall"));
        Assert.True(FilterValues.Compare("Basic Wall", "not_equals", "Curtain"));
        Assert.False(FilterValues.Compare("Basic Wall", "not_equals", "BASIC WALL"));
        Assert.True(FilterValues.Compare("100mm Gypsum Wall", "contains", "gypsum"));
        Assert.True(FilterValues.Compare("100mm Gypsum Wall", "not_contains", "brick"));
        Assert.True(FilterValues.Compare("C1 400x400", "begins_with", "c1"));
        Assert.True(FilterValues.Compare("C1 400x400", "ends_with", "400"));
    }

    [Fact]
    public void Equals_on_numbers_allows_for_float_drift() =>
        Assert.True(FilterValues.Compare(100.0000000001, "equals", 100.0));

    [Fact]
    public void The_numeric_comparisons()
    {
        Assert.True(FilterValues.Compare(150.0, "greater", 100.0));
        Assert.False(FilterValues.Compare(100.0, "greater", 100.0));
        Assert.True(FilterValues.Compare(100.0, "greater_equal", 100.0));
        Assert.True(FilterValues.Compare(50.0, "less", 100.0));
        Assert.True(FilterValues.Compare(100.0, "less_equal", 100.0));
    }

    [Fact]
    public void Between_is_inclusive_and_does_not_care_which_way_round()
    {
        Assert.True(FilterValues.Compare(100.0, "between", new object?[] { 100.0, 200.0 }));
        Assert.True(FilterValues.Compare(200.0, "between", new object?[] { 100.0, 200.0 }));
        Assert.False(FilterValues.Compare(99.0, "between", new object?[] { 100.0, 200.0 }));
        Assert.True(FilterValues.Compare(150.0, "between", new object?[] { 200.0, 100.0 }));
    }

    [Fact]
    public void Is_empty_covers_null_and_blank()
    {
        Assert.True(FilterValues.Compare(null, "is_empty", null));
        Assert.True(FilterValues.Compare("", "is_empty", null));
        Assert.True(FilterValues.Compare("   ", "is_empty", null));
        Assert.False(FilterValues.Compare("x", "is_empty", null));
        Assert.True(FilterValues.Compare("x", "is_not_empty", null));
        Assert.False(FilterValues.Compare(null, "is_not_empty", null));
    }

    [Theory]
    [InlineData("equals")]
    [InlineData("not_equals")]
    [InlineData("contains")]
    [InlineData("greater")]
    [InlineData("less")]
    public void A_missing_value_never_matches_a_real_comparison(string op) =>
        Assert.False(FilterValues.Compare(null, op, "x"));

    [Fact]
    public void A_numeric_operator_against_text_says_no_rather_than_throwing() =>
        Assert.False(FilterValues.Compare("not a number", "greater", 100.0));

    [Fact]
    public void A_number_and_a_numeric_string_still_compare() =>
        Assert.True(FilterValues.Compare("150", "greater", 100.0));

    [Fact]
    public void A_yes_no_value_compares_as_words()
    {
        Assert.True(FilterValues.Compare(true, "equals", "Yes"));
        Assert.False(FilterValues.Compare(false, "equals", "yes"));
    }

    [Fact]
    public void An_unknown_operator_throws() =>
        Assert.Throws<ArgumentException>(() => FilterValues.Compare(1L, "sideways", 1L));

    [Fact]
    public void The_operator_groups_are_named_for_the_ui()
    {
        Assert.Contains("greater", FilterValues.NumericOperators);
        Assert.Contains("between", FilterValues.NumericOperators);
        Assert.DoesNotContain("contains", FilterValues.NumericOperators);
        Assert.Equal(["is_empty", "is_not_empty"], FilterValues.ValuelessOperators);
    }
}

// Ported from tests/test_filterrules.py (NameMatchingTests, DedupeTests).
public class FilterNamesTests
{
    [Theory]
    [InlineData("Basic Wall", "BASIC WALL")]
    [InlineData("  Basic Wall ", "Basic Wall")]
    [InlineData("Basic  Wall", "Basic Wall")]
    [InlineData("Basic\tWall", "Basic Wall")]
    public void Revit_calls_these_the_same_name(string left, string right) => Assert.True(FilterNames.Same(left, right));

    [Fact]
    public void Different_names_stay_different_and_null_matches_nothing()
    {
        Assert.False(FilterNames.Same("Basic Wall", "Curtain Wall"));
        Assert.False(FilterNames.Same(null, "Basic Wall"));
        Assert.False(FilterNames.Same(null, null));
    }

    [Fact]
    public void Find_returns_the_payload_of_the_matching_row()
    {
        var rows = new[] { ("Basic Wall", 1), ("Curtain Wall", 2) };
        Assert.Equal(1, FilterNames.Find(rows, "  basic   wall "));
        Assert.Equal(0, FilterNames.Find(rows, "Stacked Wall"));
        Assert.Equal(FilterNames.Key("Basic  WALL "), FilterNames.Key("basic wall"));
    }

    [Fact]
    public void Dedupe_sorts_and_the_first_payload_wins()
    {
        Assert.Equal([("Alpha", 2), ("Zeta", 1)], FilterNames.Dedupe(new (string?, int)[] { ("Zeta", 1), ("Alpha", 2) }));
        Assert.Equal([("Comments", true)], FilterNames.Dedupe(new (string?, bool)[] { ("Comments", true), ("comments", false) }));
        Assert.Single(FilterNames.Dedupe(new (string?, int)[] { ("Base  Level", 1), ("BASE LEVEL", 2) }));
        Assert.Empty(FilterNames.Dedupe(new (string?, int)[] { ("", 1), ("   ", 2), (null, 3) }));
        Assert.Equal(["Alpha", "Zeta"], FilterNames.Dedupe(["Zeta", "Alpha", "alpha"]));
        Assert.Empty(FilterNames.Dedupe(Array.Empty<string?>()));
    }

    [Fact]
    public void The_filterable_source_comes_first_so_its_flag_survives()
    {
        var merged = FilterNames.Dedupe(new (string?, bool)[] { ("Area", true), ("Area", false), ("Mark", false), ("Type Mark", false) });
        Assert.Equal([("Area", true), ("Mark", false), ("Type Mark", false)], merged);
    }
}
