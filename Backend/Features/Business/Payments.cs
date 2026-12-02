using System.Security.Claims;
using Dapper;
using Npgsql;

namespace Caja;

internal static class Payments
{
    public sealed record Correction(decimal Amount);
    private sealed record Receipt(int Id, int ContractId, decimal Amount, DateTime PaidAt, int TurnId, decimal OriginalAmount, bool Active);
    private sealed record Adjustment(string Action, decimal Amount, DateTime ChangedAt, int ActorId);
    private sealed record Operator(int CashierId, int BoxId);

    private const string SelectReceipt = """
        SELECT p.id,p.contract_id AS ContractId,COALESCE(last.amount,p.amount) AS Amount,p.paid_at AS PaidAt,
            p.turn_id AS TurnId,p.amount AS OriginalAmount,(last.action IS DISTINCT FROM 'ANULACION') AS Active
        FROM payments p LEFT JOIN LATERAL (
            SELECT a.action,a.amount FROM payment_adjustments a WHERE a.payment_id=p.id ORDER BY a.id DESC LIMIT 1
        ) last ON true
        """;

    public static async Task<IResult> List(int? contractId, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        var rows = await db.QueryAsync<Receipt>($"""
            {SelectReceipt} WHERE (@contractId::int IS NULL OR p.contract_id=@contractId) ORDER BY p.id DESC
            """, new { contractId });
        return Results.Ok(rows);
    }

    public static async Task<IResult> Get(int id, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        var detail = await Detail(db, tx, id);
        await tx.CommitAsync();
        return Results.Ok(detail);
    }

    public static async Task<IResult> Correct(int id, Correction input, ClaimsPrincipal actor, NpgsqlDataSource source)
    {
        BusinessRules.Money(input.Amount);
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var current = await LockOwnReceipt(db, tx, id, actor);
        if (!current.Active) throw new ApiError(409, "El pago está anulado.");
        if (current.Amount != input.Amount)
            await AddAdjustment(db, tx, id, "CORRECCION", input.Amount, actor);
        var detail = await Detail(db, tx, id);
        await tx.CommitAsync();
        return Results.Ok(detail);
    }

    public static async Task<IResult> Void(int id, ClaimsPrincipal actor, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var current = await LockOwnReceipt(db, tx, id, actor);
        if (current.Active)
            await AddAdjustment(db, tx, id, "ANULACION", current.Amount, actor);
        await tx.CommitAsync();
        return Results.NoContent();
    }

    private static async Task<Receipt> LockOwnReceipt(NpgsqlConnection db, NpgsqlTransaction tx, int id, ClaimsPrincipal actor)
    {
        var sessionId = Operations.SessionId(actor);
        var owner = await db.QuerySingleOrDefaultAsync<Operator>("""
            SELECT t.cashier_id AS CashierId,t.box_id AS BoxId
            FROM payments p JOIN ops_tickets t ON t.id=p.turn_id
            WHERE p.id=@id
            """, new { id }, tx) ?? throw new ApiError(404, "Pago no encontrado.");
        if (owner.CashierId != actor.ActorId())
            throw new ApiError(403, "Solo el cajero que registró el pago puede ajustarlo.");
        await Operations.RequireBoxSessionAsync(db, tx, owner.BoxId, actor.ActorId(), sessionId);
        await db.ExecuteScalarAsync<int>("SELECT id FROM payments WHERE id=@id FOR UPDATE", new { id }, tx);
        return await Read(db, tx, id);
    }

    private static Task AddAdjustment(NpgsqlConnection db, NpgsqlTransaction tx, int id, string action,
        decimal amount, ClaimsPrincipal actor) =>
        db.ExecuteAsync("""
            INSERT INTO payment_adjustments(payment_id,action,amount,actor_id,session_id)
            VALUES (@id,@action,@amount,@actorId,@sessionId)
            """, new { id, action, amount, actorId = actor.ActorId(), sessionId = Operations.SessionId(actor) }, tx);

    private static async Task<Receipt> Read(NpgsqlConnection db, NpgsqlTransaction tx, int id) =>
        await db.QuerySingleOrDefaultAsync<Receipt>($"{SelectReceipt} WHERE p.id=@id", new { id }, tx)
        ?? throw new ApiError(404, "Pago no encontrado.");

    private static async Task<object> Detail(NpgsqlConnection db, NpgsqlTransaction tx, int id)
    {
        var receipt = await Read(db, tx, id);
        var history = await db.QueryAsync<Adjustment>("""
            SELECT action,amount,changed_at AS ChangedAt,actor_id AS ActorId
            FROM payment_adjustments WHERE payment_id=@id ORDER BY id
            """, new { id }, tx);
        return new { receipt.Id, receipt.ContractId, receipt.Amount, receipt.PaidAt, receipt.TurnId,
            receipt.OriginalAmount, receipt.Active, history };
    }
}
