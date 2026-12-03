using System.Data;
using Dapper;
using Npgsql;

namespace Caja;

internal sealed class PaymentQueries(NpgsqlDataSource source) : IPaymentQueries
{
    public async Task<IEnumerable<PaymentView>> List(int? contractId)
    {
        await using var db = await source.OpenConnectionAsync();
        return await new PaymentRepository(db).List(contractId);
    }

    public async Task<PaymentDetail> Get(int id)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var transaction = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var result = await new PaymentRepository(db, transaction).Detail(id);
        await transaction.CommitAsync();
        return result;
    }
}

internal sealed class PaymentRepository(NpgsqlConnection db, NpgsqlTransaction? transaction = null) : IPaymentChanges
{
    private const string SelectReceipt = """
        SELECT p.id,p.contract_id AS ContractId,COALESCE(last.amount,p.amount) AS Amount,p.paid_at AS PaidAt,
            p.turn_id AS TurnId,p.amount AS OriginalAmount,(last.action IS DISTINCT FROM 'ANULACION') AS Active
        FROM payments p LEFT JOIN LATERAL (
            SELECT a.action,a.amount FROM payment_adjustments a WHERE a.payment_id=p.id ORDER BY a.id DESC LIMIT 1
        ) last ON true
        """;

    public Task<IEnumerable<PaymentView>> List(int? contractId) =>
        db.QueryAsync<PaymentView>($"""
            {SelectReceipt} WHERE (@contractId::int IS NULL OR p.contract_id=@contractId) ORDER BY p.id DESC
            """, new { contractId }, transaction);

    public Task<PaymentOperator?> FindOperator(int id) =>
        db.QuerySingleOrDefaultAsync<PaymentOperator>("""
            SELECT t.cashier_id AS CashierId,t.box_id AS BoxId
            FROM payments p JOIN ops_tickets t ON t.id=p.turn_id
            WHERE p.id=@id
            """, new { id }, transaction);

    public async Task<PaymentView> Lock(int id)
    {
        await db.ExecuteScalarAsync<int>("SELECT id FROM payments WHERE id=@id FOR UPDATE", new { id }, transaction);
        return await Read(id);
    }

    public Task AddAdjustment(int id, string action, decimal amount, BusinessActor actor) =>
        db.ExecuteAsync("""
            INSERT INTO payment_adjustments(payment_id,action,amount,actor_id,session_id)
            VALUES (@id,@action,@amount,@actorId,@sessionId)
            """, new { id, action, amount, actorId = actor.Id, sessionId = actor.SessionId }, transaction);

    private async Task<PaymentView> Read(int id) =>
        await db.QuerySingleOrDefaultAsync<PaymentView>($"{SelectReceipt} WHERE p.id=@id", new { id }, transaction)
        ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Pago no encontrado.");

    public async Task<PaymentDetail> Detail(int id)
    {
        var receipt = await Read(id);
        var history = await db.QueryAsync<PaymentAdjustment>("""
            SELECT action,amount,changed_at AS ChangedAt,actor_id AS ActorId
            FROM payment_adjustments WHERE payment_id=@id ORDER BY id
            """, new { id }, transaction);
        return new(receipt.Id, receipt.ContractId, receipt.Amount, receipt.PaidAt, receipt.TurnId,
            receipt.OriginalAmount, receipt.Active, history);
    }
}
