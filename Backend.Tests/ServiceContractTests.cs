namespace Caja.Tests;

public sealed class ServiceContractTests
{
    private static readonly DateOnly Today = new(2026, 12, 2);
    private static readonly DateOnly End = Today.AddDays(30);

    private static ServiceContract CurrentContract() =>
        ServiceContract.Open(1, 2, 3, Today, End) with { Id = 7 };

    [Fact]
    public void ContractCanStartAndEndTheSameDay()
    {
        var contract = ServiceContract.Open(1, 2, 3, Today, Today);

        Assert.Equal(ServiceContract.Current, contract.Status);
        Assert.Equal(Today, contract.StartDate);
        Assert.Equal(Today, contract.EndDate);
        Assert.Null(contract.PreviousContractId);
    }

    [Fact]
    public void OpeningWithPastEndDateIsInvalid()
    {
        var failure = Assert.Throws<DomainRuleException>(() =>
            ServiceContract.Open(1, 2, 3, Today, Today.AddDays(-1)));

        Assert.Equal(DomainRuleKind.Invalid, failure.Kind);
    }

    [Fact]
    public void RenewalSuspendsOriginalAndPreservesEndDateClientAndPaymentMethod()
    {
        var original = CurrentContract();
        var replacementDate = Today.AddDays(4);
        var (previous, renewal) = original.Renew(replacementDate, 5, 100, 300);

        Assert.Equal(original with { Status = ServiceContract.Replaced }, previous);
        Assert.Equal(ServiceContract.Renewed, renewal.Status);
        Assert.Equal(original.Id, renewal.PreviousContractId);
        Assert.Equal(original.ClientId, renewal.ClientId);
        Assert.Equal(original.PaymentMethodId, renewal.PaymentMethodId);
        Assert.Equal(5, renewal.ServiceId);
        Assert.Equal(replacementDate, renewal.StartDate);
        Assert.Equal(original.EndDate, renewal.EndDate);
    }

    [Fact]
    public void RenewalRequiresDifferentSpeedEvenWhenPlanIdChanges()
    {
        var failure = Assert.Throws<DomainRuleException>(() => CurrentContract().Renew(Today, 5, 100, 100));

        Assert.Equal(DomainRuleKind.Conflict, failure.Kind);
    }

    [Theory]
    [InlineData(ServiceContract.Cancelled)]
    [InlineData(ServiceContract.Replaced)]
    public void PaymentRejectsNonCurrentStatuses(string status)
    {
        var contract = CurrentContract() with { Status = status };
        var failure = Assert.Throws<DomainRuleException>(() => contract.RegisterPayment(Today, 15.50m, 30));

        Assert.Equal(DomainRuleKind.Conflict, failure.Kind);
    }

    [Fact]
    public void PaymentAcceptsEndDateAndRecordsTheCorrectTurn()
    {
        var contract = CurrentContract();

        Assert.Equal(new ContractPayment(contract.Id, 15.50m, 30), contract.RegisterPayment(End, 15.50m, 30));
        var failure = Assert.Throws<DomainRuleException>(() => contract.RegisterPayment(End.AddDays(1), 15.50m, 30));
        Assert.Equal(DomainRuleKind.Conflict, failure.Kind);
    }

    [Fact]
    public void PaymentMethodChangeKeepsTermAndRejectsSelectingTheSameMethod()
    {
        var contract = CurrentContract();

        Assert.Equal(contract with { PaymentMethodId = 4 }, contract.ChangePaymentMethod(Today, 4));
        var failure = Assert.Throws<DomainRuleException>(() => contract.ChangePaymentMethod(Today, contract.PaymentMethodId));
        Assert.Equal(DomainRuleKind.Conflict, failure.Kind);
    }

    [Fact]
    public void CancellationEndsTheContractOnTheOperationDate()
    {
        var contract = CurrentContract();

        Assert.Equal(contract with { Status = ServiceContract.Cancelled, EndDate = Today }, contract.Cancel(Today));
    }
}
