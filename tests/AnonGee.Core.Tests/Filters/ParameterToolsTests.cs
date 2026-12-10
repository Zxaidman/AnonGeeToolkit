using AnonGee.Core.Filters;
using AnonGee.Core.Filters.Combine;
using AnonGee.Core.Filters.Parameters;

namespace AnonGee.Core.Tests.Filters;

// New: the pure parts of One/Multi Filter Parameter and Parameter Combine, which the Python
// tools kept inline in their scripts.
public class ParameterFilterTests
{
    private static ParameterSample Text(string text) => new(text, ParameterStorage.Text, null);

    private static ParameterSample Length(string shown, double raw) => new(shown, ParameterStorage.Real, raw);

    [Theory]
    [InlineData("equals", "door", true)]
    [InlineData("does not equal", "door", false)]
    [InlineData("contains", "OO", true)]
    [InlineData("does not contain", "x", true)]
    [InlineData("begins with", "do", true)]
    [InlineData("does not begin with", "do", false)]
    [InlineData("ends with", "R", true)]
    [InlineData("does not end with", "r", false)]
    public void Text_operators_ignore_case(string op, string value, bool expected) =>
        Assert.Equal(expected, ParameterFilter.Matches(Text("Door"), op, value));

    [Fact]
    public void Numbers_compare_as_the_user_reads_them()
    {
        Assert.True(ParameterFilter.Matches(Length("3000 mm", 9.84), "is greater than", "2500"));
        Assert.False(ParameterFilter.Matches(Length("3000 mm", 9.84), "is less than", "2500"));
        Assert.True(ParameterFilter.Matches(Length("3000 mm", 9.84), "is less than or equal to", "3000"));
        Assert.True(ParameterFilter.Matches(Length("3000 mm", 9.84), "equals", "3000 MM"));
    }

    [Fact]
    public void A_picked_display_value_maps_to_its_raw_number()
    {
        var map = new Dictionary<string, double> { ["Level 1"] = 2.0 };
        Assert.True(ParameterFilter.Matches(new ParameterSample("Level 2", ParameterStorage.Whole, 3), "is greater than", "Level 1", map));
    }

    [Fact]
    public void Numeric_operators_on_text_or_a_missing_value_never_match()
    {
        Assert.False(ParameterFilter.Matches(Text("12"), "is greater than", "1"));
        Assert.False(ParameterFilter.Matches(null, "equals", ""));
        Assert.False(ParameterFilter.Matches(Length("abc", 1), "is greater than", "zzz"));
    }

    [Fact]
    public void All_and_any_over_several_conditions()
    {
        var values = new Dictionary<string, ParameterSample> { ["Mark"] = Text("D1"), ["Comments"] = Text("hold") };
        ParameterSample? Read(string p) => values.GetValueOrDefault(p);
        ParameterCondition[] conditions = [new("Mark", "equals", "D1"), new("Comments", "equals", "go")];
        Assert.False(ParameterFilter.MatchesAll(conditions, Read, matchAll: true));
        Assert.True(ParameterFilter.MatchesAll(conditions, Read, matchAll: false));
        Assert.True(ParameterFilter.MatchesAll([new("", "equals", "x")], Read, matchAll: false));
    }

    [Theory]
    [InlineData("3000 mm", 3000.0)]
    [InlineData("3 000,5 mm", 3000.5)]
    [InlineData("1,234.5", 1234.5)]
    [InlineData("-12 deg", -12.0)]
    [InlineData("no digits", null)]
    public void Extract_numeric_reads_the_first_number(string text, double? expected) =>
        Assert.Equal(expected, ParameterFilter.ExtractNumeric(text));

    [Fact]
    public void Numeric_parameters_get_numeric_operators() =>
        Assert.Contains("is greater than", ParameterFilter.OperatorsFor(numeric: true));
}

public class ParameterEditTests
{
    [Theory]
    [InlineData("Prefix", "X-", "", "X-D1")]
    [InlineData("Suffix", "-X", "", "D1-X")]
    [InlineData("Replace", "1", "2", "D2")]
    [InlineData("Replace", "", "2", "D1")]
    [InlineData("Set", "new", "", "new")]
    [InlineData("Delete", "", "", "(deleted)")]
    public void The_preview_reads_like_the_edit(string op, string value, string replacement, string expected) =>
        Assert.Equal(expected, ParameterEdit.Preview("D1", op, value, replacement));

    [Fact]
    public void Text_operations_refuse_numbers_and_an_empty_search()
    {
        Assert.Equal(ParameterWriteKind.Refused, ParameterEdit.Plan(ParameterStorage.Real, "1", ParameterEdit.Prefix, "x", "").Kind);
        Assert.Equal(ParameterWriteKind.Refused, ParameterEdit.Plan(ParameterStorage.Text, "1", ParameterEdit.Replace, "", "y").Kind);
        Assert.Equal(new ParameterWrite(ParameterWriteKind.Text, "X-D1"), ParameterEdit.Plan(ParameterStorage.Text, "D1", ParameterEdit.Prefix, "X-", ""));
    }

    [Fact]
    public void Delete_clears_each_storage_its_own_way()
    {
        Assert.Equal(new ParameterWrite(ParameterWriteKind.Text, ""), ParameterEdit.Plan(ParameterStorage.Text, "D1", ParameterEdit.Delete, "", ""));
        Assert.Equal(0L, ParameterEdit.Plan(ParameterStorage.Whole, "3", ParameterEdit.Delete, "", "").Whole);
        Assert.Equal(-1L, ParameterEdit.Plan(ParameterStorage.Reference, "[3] L", ParameterEdit.Delete, "", "").Whole);
    }

    [Theory]
    [InlineData("Yes", 1L)]
    [InlineData("off", 0L)]
    public void Set_on_an_integer_understands_yes_and_no(string value, long expected)
    {
        var plan = ParameterEdit.Plan(ParameterStorage.Whole, "", ParameterEdit.Set, value, "");
        Assert.Equal(ParameterWriteKind.Whole, plan.Kind);
        Assert.Equal(expected, plan.Whole);
    }

    [Fact]
    public void Set_on_numbers_tries_revits_parse_first_with_a_plain_number_fallback()
    {
        var whole = ParameterEdit.Plan(ParameterStorage.Whole, "", ParameterEdit.Set, "12.7", "");
        Assert.Equal((ParameterWriteKind.ValueString, 12L), (whole.Kind, whole.Whole));
        var real = ParameterEdit.Plan(ParameterStorage.Real, "", ParameterEdit.Set, "1200 mm", "");
        Assert.Equal((ParameterWriteKind.ValueString, (double?)null), (real.Kind, real.Real));
    }

    [Fact]
    public void Set_on_a_reference_takes_a_bracketed_id_or_a_number()
    {
        Assert.Equal(311L, ParameterEdit.Plan(ParameterStorage.Reference, "", ParameterEdit.Set, "[311] Level 1", "").Whole);
        Assert.Equal(42L, ParameterEdit.Plan(ParameterStorage.Reference, "", ParameterEdit.Set, "42", "").Whole);
        Assert.Equal(ParameterWriteKind.Refused, ParameterEdit.Plan(ParameterStorage.Reference, "", ParameterEdit.Set, "Level 1", "").Kind);
        Assert.Null(ParameterEdit.BracketInt("Level [3]"));
    }
}

public class SafeMathTests
{
    [Theory]
    [InlineData("1 + 2 * 3", "7")]
    [InlineData("(1 + 2) * 3", "9")]
    [InlineData("7 / 2", "3.5")]
    [InlineData("7 // 2", "3")]
    [InlineData("-7 // 2", "-4")]
    [InlineData("-7 % 3", "2")]
    [InlineData("2 ** 10", "1024")]
    [InlineData("-2 ** 2", "-4")]
    [InlineData("2 ** -1", "0.5")]
    [InlineData("round(2.5)", "2")]
    [InlineData("max(1, 5, 3)", "5")]
    [InlineData("SQRT(16)", "4.0")]
    [InlineData("1.5 * 2", "3.0")]
    public void It_evaluates_like_python(string expression, string expected) =>
        Assert.Equal(expected, SafeMath.Format(SafeMath.Evaluate(expression)));

    [Theory]
    [InlineData("__import__('os')")]
    [InlineData("1 +")]
    [InlineData("open(1)")]
    [InlineData("1 / 0")]
    [InlineData("")]
    public void Anything_else_is_refused(string expression) =>
        Assert.ThrowsAny<Exception>(() => SafeMath.Evaluate(expression));
}

public class ParameterCombinationTests
{
    private static Dictionary<string, CombineValue> Element(string mark, string width = "600", string height = "900") => new()
    {
        ["Mark"] = new CombineValue(ParameterStorage.Text, mark, "0.0", false),
        ["Width"] = new CombineValue(ParameterStorage.Real, width + " mm", width, false),
        ["Height"] = new CombineValue(ParameterStorage.Real, height + " mm", height, false),
        ["Count"] = new CombineValue(ParameterStorage.Whole, "3", "3", false),
    };

    private static IReadOnlyList<CombinePreview> Preview(CombineSettings settings, params bool[] apply) =>
        ParameterCombination.Preview([Element("d1"), Element("d2"), Element("d3")], apply.Length > 0 ? apply : [true, true, true], settings);

    [Fact]
    public void Variables_and_the_open_token_are_found()
    {
        Assert.Equal(["Width", "Height"], ParameterCombination.Variables("{Width} x {Height}"));
        Assert.Equal("Wi", ParameterCombination.OpenToken("{Mark}-{Wi"));
        Assert.Null(ParameterCombination.OpenToken("{Mark}-"));
    }

    [Fact]
    public void A_text_formula_substitutes_display_values()
    {
        var previews = Preview(new CombineSettings("Mark", CombineMode.Formula, Formula: "{Mark}-{Width}"));
        Assert.Equal("d1-600 mm", previews[0].Text);
        Assert.True(previews[0].Ok);
    }

    [Fact]
    public void Evaluate_math_works_between_quoted_literals()
    {
        var preview = Preview(new CombineSettings("Mark", CombineMode.Formula, Formula: "{Count} * 2\" pcs\"", EvaluateMath: true));
        Assert.Equal("6 pcs", preview[0].Text);
    }

    [Fact]
    public void A_numeric_target_evaluates_raw_numbers()
    {
        Assert.Equal("1500.0", Preview(new CombineSettings("Width", CombineMode.Formula, Formula: "{Width} + {Height}"))[0].Text);
        Assert.Equal("4", Preview(new CombineSettings("Count", CombineMode.Formula, Formula: "{Count} + 0.6"))[0].Text);
        var bad = Preview(new CombineSettings("Width", CombineMode.Formula, Formula: "{Width} +"))[0];
        Assert.False(bad.Ok);
        Assert.StartsWith("Syntax error", bad.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_target_is_an_error_row() =>
        Assert.Equal(new CombinePreview("Missing target parameter", false), Preview(new CombineSettings("Nope", CombineMode.Formula, Formula: "x"))[0]);

    [Fact]
    public void Find_replace_affix_and_case()
    {
        Assert.Equal("D9", Preview(new CombineSettings("Mark", CombineMode.FindReplace, Find: "d1", Replace: "D9"))[0].Text);
        Assert.Equal("A-D1-Z", Preview(new CombineSettings("Mark", CombineMode.Affix, TextCase: "UPPERCASE", Prefix: "a-", Suffix: "-z"))[0].Text);
    }

    [Fact]
    public void The_sequence_counts_only_ticked_rows()
    {
        var previews = Preview(new CombineSettings("Mark", CombineMode.Sequence, SequenceStart: "Door-08", SequenceStep: "2"), true, false, true);
        Assert.Equal(["Door-08", "d2", "Door-10"], previews.Select(p => p.Text));
        Assert.Equal("Door-100", ParameterCombination.SequenceValue("Door-99", 1, 1));
        Assert.Equal("Door2", ParameterCombination.SequenceValue("Door", 1, 2));
    }

    [Theory]
    [InlineData("hello wORLD", "Title Case", "Hello World")]
    [InlineData("10mm door", "Title Case", "10Mm Door")]
    [InlineData("Abc", "lowercase", "abc")]
    [InlineData("Abc", "Keep Original", "Abc")]
    public void Text_case_follows_python(string text, string textCase, string expected) =>
        Assert.Equal(expected, ParameterCombination.ApplyCase(text, textCase));

    [Fact]
    public void Apply_refuses_errors_and_text_into_numbers()
    {
        var number = new CombineValue(ParameterStorage.Real, "1", "1", false);
        Assert.Null(ParameterCombination.CheckBeforeApply([(1, new CombinePreview("12.5", true), number)]));
        Assert.Contains("Error on ID 2", ParameterCombination.CheckBeforeApply([(2, new CombinePreview("Syntax error: x", false), number)]), StringComparison.Ordinal);
        Assert.Contains("Format Error", ParameterCombination.CheckBeforeApply([(3, new CombinePreview("abc", true), number)]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1.0 / 3.0, "0.333333")]
    [InlineData(1500.0, "1500")]
    [InlineData(0.00001, "1e-05")]
    public void Format_g_matches_python(double value, string expected) =>
        Assert.Equal(expected, ParameterCombination.FormatG(value));
}
