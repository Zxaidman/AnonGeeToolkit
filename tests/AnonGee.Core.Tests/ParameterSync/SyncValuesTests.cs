using AnonGee.Core.ParameterSync;

namespace AnonGee.Core.Tests.ParameterSync;

public class SyncValuesTests
{
    [Theory]
    [InlineData(SyncValueKind.Number, "200", "200.0000000001", true)]
    [InlineData(SyncValueKind.Number, "200", "200.5", false)]
    [InlineData(SyncValueKind.WholeNumber, "3", "3.0", true)]
    [InlineData(SyncValueKind.YesNo, "Yes", "TRUE", true)]
    [InlineData(SyncValueKind.YesNo, "No", "1", false)]
    [InlineData(SyncValueKind.ElementRef, "[311] Level 1", "[311] Level 01 renamed", true)]
    [InlineData(SyncValueKind.ElementRef, "[311] Level 1", "311", true)]
    [InlineData(SyncValueKind.Text, "abc", "ABC", false)]
    [InlineData(SyncValueKind.Text, "", null, true)]
    public void Same_compares_by_meaning(SyncValueKind kind, string a, string? b, bool same) =>
        Assert.Equal(same, SyncValues.Same(kind, a, b));

    [Fact]
    public void Plans_writes_people_can_type()
    {
        Assert.Equal(new SyncWrite(SyncValueKind.Number, Number: 1200.5), SyncValues.Plan(SyncValueKind.Number, "1200.5").Write);
        Assert.Equal(new SyncWrite(SyncValueKind.YesNo, Whole: 1), SyncValues.Plan(SyncValueKind.YesNo, "yes").Write);
        Assert.Equal(new SyncWrite(SyncValueKind.ElementRef, Whole: 311), SyncValues.Plan(SyncValueKind.ElementRef, "[311] Level 1").Write);
        Assert.Equal(new SyncWrite(SyncValueKind.ElementRef, Whole: -1), SyncValues.Plan(SyncValueKind.ElementRef, "").Write);
        Assert.Equal(new SyncWrite(SyncValueKind.Text, Text: ""), SyncValues.Plan(SyncValueKind.Text, "  ").Write);
    }

    [Theory]
    [InlineData(SyncValueKind.Number, "wide", "not a number")]
    [InlineData(SyncValueKind.Number, "", "type 0")]
    [InlineData(SyncValueKind.WholeNumber, "2.5", "not a whole number")]
    [InlineData(SyncValueKind.YesNo, "maybe", "not Yes or No")]
    [InlineData(SyncValueKind.ElementRef, "Level 1", "[id]")]
    public void Refuses_values_that_do_not_fit_with_a_reason(SyncValueKind kind, string text, string reason)
    {
        var (write, error) = SyncValues.Plan(kind, text);

        Assert.Null(write);
        Assert.Contains(reason, error, StringComparison.Ordinal);
    }

    [Fact]
    public void Cell_values_lose_conversion_noise_but_keep_type() =>
        Assert.Equal(3000.0, SyncValues.ToCell(2999.9999999999995));
}
