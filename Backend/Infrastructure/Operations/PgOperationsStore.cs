using Dapper;
using Npgsql;

namespace Caja;

internal sealed class PgOperationsStore(NpgsqlDataSource source) : IOperationsStore
{
    private const string BoxQuery = """
        SELECT b.id, b.name, b.active,
               ARRAY(SELECT cashier_id FROM ops_box_cashiers WHERE box_id=b.id AND slot IS NOT NULL ORDER BY slot) AS cashierIds,
               s.user_id AS operatorId, COALESCE(s.id=@sessionId, false) AS ownedBySession
        FROM ops_boxes b
        LEFT JOIN auth_sessions s ON s.id=b.open_session_id
             AND s.revoked_at IS NULL AND s.expires_at > clock_timestamp()
        WHERE b.active AND (@id::integer IS NULL OR b.id=@id)
            AND (@role <> 'CAJERO' OR EXISTS
                (SELECT 1 FROM ops_box_cashiers bc WHERE bc.box_id=b.id AND bc.slot IS NOT NULL AND bc.cashier_id=@actorId))
        ORDER BY b.id
        """;

    internal const string TicketFields = """
        SELECT id, code, type, box_id AS boxId, manager_id AS managerId, cashier_id AS cashierId,
               created_at AS createdAt, attended_at AS attendedAt,
        """;

    private const string TicketList = TicketFields + """
         CASE WHEN status='EN_ATENCION' AND NOT EXISTS(
                SELECT 1 FROM ops_boxes b JOIN auth_sessions s ON s.id=b.open_session_id
                JOIN app_users u ON u.id=s.user_id
                WHERE b.id=t.box_id AND u.status='ACTIVE' AND u.role='CAJERO'
                  AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
            ) THEN 'PENDIENTE' ELSE status END AS status
        FROM ops_tickets t
        WHERE (@id::integer IS NULL OR id=@id) AND
            (@role='ADMIN' OR (@role='GESTOR' AND manager_id=@actorId) OR (@role='CAJERO' AND cashier_id=@actorId))
        ORDER BY id DESC
        """;

    public async Task<T> InTransaction<T>(Func<IOperationsTransaction, Task<T>> work)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var result = await work(new PgOperationsTransaction(db, tx));
        await tx.CommitAsync();
        return result;
    }

    public Task InTransaction(Func<IOperationsTransaction, Task> work) => InTransaction(async transaction =>
    {
        await work(transaction);
        return true;
    });

    public async Task<IEnumerable<BoxView>> Boxes(int? id, OperationsActor actor)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.QueryAsync<BoxView>(BoxQuery, new { id, actor.Role, actorId = actor.Id, actor.SessionId });
    }

    public async Task<IEnumerable<TicketView>> Tickets(int? id, OperationsActor actor)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.QueryAsync<TicketView>(TicketList, new { id, actor.Role, actorId = actor.Id });
    }

    public async Task<int> CreateBox(string name)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.ExecuteScalarAsync<int>("INSERT INTO ops_boxes(name) VALUES (@name) RETURNING id", new { name });
    }

    public async Task<bool> RenameBox(int id, string name)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.ExecuteAsync("UPDATE ops_boxes SET name=@name WHERE id=@id AND active", new { id, name }) > 0;
    }
}
