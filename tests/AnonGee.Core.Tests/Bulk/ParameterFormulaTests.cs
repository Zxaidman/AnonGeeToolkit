using AnonGee.Core.Bulk.Parameters;

namespace AnonGee.Core.Tests.Bulk;

public class ParameterFormulaTests
{
    private static readonly Dictionary<string, string> Values = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Mark"] = "D01",
        ["Width"] = "600 mm",
        ["Height"] = "900 mm",
        ["Offset"] = "-5",
    };

    private static string? Lookup(string name) => Values.TryGetValue(name, out var v) ? v : null;

    [Fact]
    public void Variables_are_found_once_in_order_and_never_across_lines() =>
        Assert.Equal(["Mark", "Width"], ParameterFormula.Variables("{Mark}-{ Width }x{Mark} {broken\n}"));

    [Fact]
    public void Text_fills_in_values_as_shown()
    {
        Assert.Equal("D01: 600 mm x 900 mm", ParameterFormula.Text("{Mark}: {Width} x {Height}", Lookup, out var error));
        Assert.Null(error);
    }

    [Fact]
    public void Text_names_the_missing_parameter()
    {
        Assert.Null(ParameterFormula.Text("{Nope}", Lookup, out var error));
        Assert.Contains("Nope", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{Width} * 2", 1200)]
    [InlineData("{Width} + {Height}", 1500)]
    [InlineData("10 - {Offset}", 15)]
    [InlineData("max({Width}, {Height}) / 3", 300)]
    public void Number_does_the_maths_on_the_numbers_shown(string formula, double expected)
    {
        Assert.Equal(expected, ParameterFormula.Number(formula, Lookup, out var error));
        Assert.Null(error);
    }

    [Theory]
    [InlineData("{Mark} + 1", "not a number")]
    [InlineData("{Width} +", "Formula")]
    [InlineData("1 / 0", "Formula")]
    [InlineData("{Nope} * 2", "Nope")]
    public void Number_refuses_with_a_reason(string formula, string reason)
    {
        Assert.Null(ParameterFormula.Number(formula, Lookup, out var error));
        Assert.Contains(reason, error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Door-08", 0, 2, "Door-08")]
    [InlineData("Door-08", 1, 2, "Door-10")]
    [InlineData("Door-99", 1, 1, "Door-100")]
    [InlineData("Door", 0, 1, "Door")]
    [InlineData("Door", 2, 1, "Door2")]
    [InlineData("100", 3, 10, "130")]
    public void Sequence_counts_up_trailing_digits_and_keeps_their_width(string start, long index, long step, string expected) =>
        Assert.Equal(expected, ParameterFormula.Sequence(start, index, step));

    [Theory]
    [InlineData("door a", TextCase.Upper, "DOOR A")]
    [InlineData("DOOR A", TextCase.Lower, "door a")]
    [InlineData("hello wORLD", TextCase.Title, "Hello World")]
    [InlineData("10mm door", TextCase.Title, "10Mm Door")]
    public void Case_follows_the_old_tool(string text, TextCase textCase, string expected) =>
        Assert.Equal(expected, ParameterFormula.ApplyCase(text, textCase));
}
