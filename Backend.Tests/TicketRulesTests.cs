namespace Caja.Tests;

public sealed class TicketRulesTests
{
    [Theory]
    [InlineData("AC")]
    [InlineData("PS")]
    [InlineData("CS")]
    [InlineData("FP")]
    [InlineData("CC")]
    public void AcceptsEachSupportedType(string type) => Assert.Equal(type, TicketRules.RequireType(type));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ZZ")]
    public void RejectsUnrecognizedTypes(string? type) =>
        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => TicketRules.RequireType(type)).Kind);

    [Fact]
    public void OnlyPendingTicketsCanBeStartedOrEdited()
    {
        TicketRules.RequirePending(TicketRules.Pending);
        Assert.Equal(DomainRuleKind.Conflict,
            Assert.Throws<DomainRuleException>(() => TicketRules.RequirePending(TicketRules.InProgress)).Kind);
    }

    [Theory]
    [InlineData(TicketRules.Pending, "CS", "CS")]
    [InlineData(TicketRules.InProgress, "PS", "CS")]
    [InlineData("ATENDIDO", "CS", "CS")]
    public void ProcessingRejectsWrongStatusOrType(string status, string actual, string requested) =>
        Assert.Equal(DomainRuleKind.Conflict,
            Assert.Throws<DomainRuleException>(() => TicketRules.RequireProcess(status, actual, requested)).Kind);

    [Fact]
    public void ProcessingAcceptsAnInProgressTicketOfTheRequiredType() =>
        TicketRules.RequireProcess(TicketRules.InProgress, "CS", "CS");
}
