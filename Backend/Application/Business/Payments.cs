namespace Caja;

internal sealed class Payments(IPaymentQueries queries, IBusinessTransactions transactions)
{
    public Task<IEnumerable<PaymentView>> List(int? contractId) => queries.List(contractId);

    public Task<PaymentDetail> Get(int id) => queries.Get(id);

    public Task<PaymentDetail> Correct(int id, decimal amount, BusinessActor actor)
    {
        BusinessRules.Money(amount);
        return transactions.Execute<PaymentDetail>(async transaction =>
        {
            var current = await LockOwnReceipt(transaction, id, actor);
            if (!current.Active) throw new ApplicationError(ApplicationErrorKind.Conflict, "El pago está anulado.");
            if (current.Amount != amount)
                await transaction.Payments.AddAdjustment(id, "CORRECCION", amount, actor);
            return await transaction.Payments.Detail(id);
        });
    }

    public Task Void(int id, BusinessActor actor) =>
        transactions.Execute(async transaction =>
        {
            var current = await LockOwnReceipt(transaction, id, actor);
            if (current.Active)
                await transaction.Payments.AddAdjustment(id, "ANULACION", current.Amount, actor);
        });

    private static async Task<PaymentView> LockOwnReceipt(IBusinessTransaction transaction, int id, BusinessActor actor)
    {
        var owner = await transaction.Payments.FindOperator(id)
            ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Pago no encontrado.");
        if (owner.CashierId != actor.Id)
            throw new ApplicationError(ApplicationErrorKind.Forbidden, "Solo el cajero que registró el pago puede ajustarlo.");
        await transaction.RequireBoxSession(owner.BoxId, actor);
        return await transaction.Payments.Lock(id);
    }
}
