namespace Caja;

internal readonly record struct BusinessActor(int Id, Guid SessionId);

internal sealed record ClientView(int Id, string FirstName, string LastName, string Identification, string Email,
    string Phone, string Address, string AddressReference, bool Active);

internal sealed record ServiceView(int Id, string Name, string Description, string Equipment, int SpeedMbps,
    decimal Price, bool Active);

internal sealed record PaymentMethodView(int Id, string Name, bool Active);

internal sealed record ContractView(int Id, int ClientId, int ServiceId, int PaymentMethodId,
    string StartDate, string EndDate, string Status, int? PreviousContractId);

internal sealed record PaymentReceipt(int Id, int ContractId, decimal Amount, DateTime PaidAt, int TurnId);

internal sealed record PaymentView(int Id, int ContractId, decimal Amount, DateTime PaidAt, int TurnId,
    decimal OriginalAmount, bool Active);

internal sealed record PaymentAdjustment(string Action, decimal Amount, DateTime ChangedAt, int ActorId);

internal sealed record PaymentDetail(int Id, int ContractId, decimal Amount, DateTime PaidAt, int TurnId,
    decimal OriginalAmount, bool Active, IEnumerable<PaymentAdjustment> History);

internal sealed record PaymentOperator(int CashierId, int BoxId);
