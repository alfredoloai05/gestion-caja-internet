namespace Caja;

internal sealed class Contracts(IContractQueries queries, IBusinessTransactions transactions)
{
    public Task<IEnumerable<ContractView>> List(int? clientId) => queries.List(clientId);

    public async Task<ContractView> Get(int id) =>
        await queries.Get(id) ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Contrato no encontrado.");

    public Task<ContractView> Create(NewContract input, BusinessActor actor) =>
        Attend<ContractView>(actor, input.TurnId, "AC", async (repository, today) =>
        {
            var proposed = ServiceContract.Open(input.ClientId, input.ServiceId, input.PaymentMethodId, today, input.EndDate);
            await repository.RequireClient(input.ClientId);
            await repository.RequireService(input.ServiceId);
            await repository.RequireMethod(input.PaymentMethodId);
            var contract = await repository.Insert(proposed, input.TurnId);
            return (contract, contract.ClientId);
        });

    public Task<PaymentReceipt> Pay(int id, NewPayment input, BusinessActor actor) =>
        Attend<PaymentReceipt>(actor, input.TurnId, "PS", async (repository, today) =>
        {
            var contract = await repository.LoadForUpdate(id);
            var payment = contract.RegisterPayment(today, input.Amount, input.TurnId);
            var receipt = await repository.InsertPayment(payment);
            return (receipt, contract.ClientId);
        });

    public Task<ContractView> Replace(int id, Replacement input, BusinessActor actor) =>
        Attend<ContractView>(actor, input.TurnId, "CS", async (repository, today) =>
        {
            var old = await repository.LoadForUpdate(id);
            var newSpeed = await repository.RequireService(input.ServiceId);
            var oldSpeed = await repository.PreviousSpeed(old.ServiceId);
            var (previous, renewal) = old.Renew(today, input.ServiceId, oldSpeed, newSpeed);
            await repository.SaveChanges(previous);
            var renewed = await repository.Insert(renewal, input.TurnId);
            return (renewed, renewed.ClientId);
        });

    public Task<ContractView> ChangeMethod(int id, ChangePaymentMethod input, BusinessActor actor) =>
        Attend<ContractView>(actor, input.TurnId, "FP", async (repository, today) =>
        {
            var old = await repository.LoadForUpdate(id);
            var change = old.ChangePaymentMethod(today, input.PaymentMethodId);
            await repository.RequireMethod(change.PaymentMethodId);
            var updated = await repository.SaveChanges(change);
            return (updated, updated.ClientId);
        });

    public Task<ContractView> Cancel(int id, int turnId, BusinessActor actor) =>
        Attend<ContractView>(actor, turnId, "CC", async (repository, today) =>
        {
            var old = await repository.LoadForUpdate(id);
            var cancelled = await repository.SaveChanges(old.Cancel(today));
            return (cancelled, cancelled.ClientId);
        });

    private Task<T> Attend<T>(BusinessActor actor, int turnId, string type,
        Func<IContractChanges, DateOnly, Task<(T Result, int ClientId)>> action) =>
        transactions.Execute<T>(async transaction =>
        {
            await transaction.CompleteTicket(turnId, type, actor);
            var (result, clientId) = await action(transaction.Contracts, BusinessRules.Today);
            await transaction.Contracts.LinkTicket(turnId, clientId);
            return result;
        });
}
