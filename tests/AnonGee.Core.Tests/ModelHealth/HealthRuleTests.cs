using AnonGee.Core.ModelHealth;

namespace AnonGee.Core.Tests.ModelHealth;

public class HealthRuleTests
{
    private static readonly HealthRule Rule = new("k", "Things", 100, 500, 1, "why");

    [Theory]
    [InlineData(0, 0, HealthStatus.Good)]
    [InlineData(100, 0, HealthStatus.Good)]
    [InlineData(300, 0.5, HealthStatus.Watch)]
    [InlineData(500, 1, HealthStatus.Poor)]
    [InlineData(5000, 1, HealthStatus.Poor)]
    public void Penalty_ramps_linearly_between_thresholds(double value, double penalty, HealthStatus status)
    {
        Assert.Equal(penalty, Rule.PenaltyOf(value), 6);
        Assert.Equal(status, Rule.StatusOf(value));
    }

    [Fact]
    public void Zero_tolerance_rule_is_poor_at_its_threshold()
    {
        var rule = new HealthRule("cad", "CAD imports", 0, 10, 2, "why");

        Assert.Equal(HealthStatus.Good, rule.StatusOf(0));
        Assert.Equal(HealthStatus.Watch, rule.StatusOf(1));
        Assert.Equal(HealthStatus.Poor, rule.StatusOf(10));
        Assert.Equal("Aim for none", rule.Guide);
    }

    [Fact]
    public void Informational_rule_never_penalises()
    {
        var rule = HealthRules.Find(HealthRules.Default, HealthKeys.Elements)!;

        Assert.True(rule.IsInformational);
        Assert.Equal(0, rule.PenaltyOf(1e9));
        Assert.Equal(HealthStatus.Info, rule.StatusOf(1e9));
        Assert.Equal("For information", rule.Guide);
    }

    [Fact]
    public void Guide_names_the_unit()
    {
        var size = HealthRules.Find(HealthRules.Default, HealthKeys.FileSize)!;

        Assert.Equal("Aim for 200 MB or fewer", size.Guide);
    }

    [Fact]
    public void Default_rules_are_well_formed()
    {
        var rules = HealthRules.Default;

        Assert.Equal(rules.Count, rules.Select(r => r.Key).Distinct().Count());
        Assert.All(rules.Where(r => !r.IsInformational), r => Assert.True(r.PoorFrom > r.GoodAtMost, r.Key));
        Assert.All(rules, r => Assert.False(string.IsNullOrWhiteSpace(r.Advice), r.Key));
    }
}
