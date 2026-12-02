namespace Caja;

public sealed record ServiceContract(int Id, int ClientId, int ServiceId, int PaymentMethodId,
    DateOnly StartDate, DateOnly EndDate, string Status, int? PreviousContractId)
{
    public const string Current = "VIG";
    public const string Renewed = "REN";
    public const string Replaced = "SUS";
    public const string Cancelled = "CAN";

    public static ServiceContract Open(int clientId, int serviceId, int methodId, DateOnly today, DateOnly end)
    {
        if (end < today)
            throw new DomainRuleException(DomainRuleKind.Invalid, "La fecha final debe ser hoy o posterior.");
        return new(0, clientId, serviceId, methodId, today, end, Current, null);
    }

    public (ServiceContract Previous, ServiceContract Renewal) Renew(DateOnly today, int newServiceId,
        int previousSpeed, int nextSpeed)
    {
        RequireCurrent(today);
        if (previousSpeed == nextSpeed)
            throw new DomainRuleException(DomainRuleKind.Conflict, "El servicio de reemplazo debe tener una velocidad diferente.");

        var renewal = new ServiceContract(0, ClientId, newServiceId, PaymentMethodId, today, EndDate, Renewed, Id);
        return (this with { Status = Replaced }, renewal);
    }

    public ServiceContract ChangePaymentMethod(DateOnly today, int newMethodId)
    {
        RequireCurrent(today);
        if (PaymentMethodId == newMethodId)
            throw new DomainRuleException(DomainRuleKind.Conflict, "El contrato ya usa esa forma de pago.");
        return this with { PaymentMethodId = newMethodId };
    }

    public ServiceContract Cancel(DateOnly today)
    {
        RequireCurrent(today);
        return this with { Status = Cancelled, EndDate = today };
    }

    public ContractPayment RegisterPayment(DateOnly today, decimal amount, int turnId)
    {
        RequireCurrent(today);
        BusinessRules.Money(amount);
        return new ContractPayment(Id, amount, turnId);
    }

    private void RequireCurrent(DateOnly today)
    {
        if (Status is not (Current or Renewed))
            throw new DomainRuleException(DomainRuleKind.Conflict, "El trámite requiere un contrato vigente.");
        if (EndDate < today)
            throw new DomainRuleException(DomainRuleKind.Conflict, "El contrato llegó a su fecha final.");
    }
}

public sealed record ContractPayment(int ContractId, decimal Amount, int TurnId);
