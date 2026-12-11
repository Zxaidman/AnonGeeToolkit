using AnonGee.Core.Bulk.Parameters;
using AnonGee.Core.Filters.Parameters;

namespace AnonGee.Core.Tests.Filters;

// The pure parameter-writing rules Bulk Parameter Edit plans with (ported from the Python
// Filter Parameter and Parameter Combine tools, which kept them inline in their scripts).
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
