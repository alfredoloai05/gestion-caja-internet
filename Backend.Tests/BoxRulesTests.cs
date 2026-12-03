namespace Caja.Tests;

public sealed class BoxRulesTests
{
    [Fact]
    public void AllowsAnEmptyAssignmentAndTwoDistinctCashiers()
    {
        Assert.Empty(BoxRules.Assignment([]));
        Assert.Equal(new[] { 1, 2 }, BoxRules.Assignment([1, 2]));
    }

    [Fact]
    public void RejectsMissingDuplicateOrOversizedAssignments()
    {
        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => BoxRules.Assignment(null)).Kind);
        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => BoxRules.Assignment([1, 1])).Kind);
        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => BoxRules.Assignment([1, 2, 3])).Kind);
    }

    [Fact]
    public void NormalizesNameAndValidatesItsBounds()
    {
        var longestName = new string('a', 80);
        Assert.Equal("Caja principal", BoxRules.Name("  Caja principal "));
        Assert.Equal(longestName, BoxRules.Name(longestName));
        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => BoxRules.Name(" ")).Kind);
        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => BoxRules.Name(longestName + "a")).Kind);
    }
}
