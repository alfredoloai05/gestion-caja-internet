using Npgsql;

namespace Caja;

internal sealed class BusinessTransactions(NpgsqlDataSource source, Privacy privacy, CustomerIdentity accounts)
    : IBusinessTransactions
{
    public async Task<T> Execute<T>(Func<IBusinessTransaction, Task<T>> work)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var transaction = await db.BeginTransactionAsync();
        var result = await work(new BusinessTransaction(db, transaction, privacy, accounts));
        await transaction.CommitAsync();
        return result;
    }

    public Task Execute(Func<IBusinessTransaction, Task> work) =>
        Execute(async transaction =>
        {
            await work(transaction);
            return true;
        });

    private sealed class BusinessTransaction(NpgsqlConnection db, NpgsqlTransaction transaction, Privacy privacy,
        CustomerIdentity accounts) : IBusinessTransaction
    {
        private readonly PgOperationsTransaction operations = new(db, transaction);

        public IClientChanges Clients { get; } = new ClientRepository.Changes(db, transaction, privacy, accounts);
        public IContractChanges Contracts { get; } = new ContractRepository(db, transaction);
        public IPaymentChanges Payments { get; } = new PaymentRepository(db, transaction);

        public Task RequireOpenBox(BusinessActor actor) =>
            OperationsAccess.RequireOpenBoxAsync(operations, actor.Id, actor.SessionId);

        public Task RequireBoxSession(int boxId, BusinessActor actor) =>
            OperationsAccess.RequireBoxSessionAsync(operations, boxId, actor.Id, actor.SessionId);

        public Task CompleteTicket(int turnId, string type, BusinessActor actor) =>
            OperationsAccess.CompleteTicketAsync(operations, turnId, actor.Id, type, actor.SessionId);
    }
}
