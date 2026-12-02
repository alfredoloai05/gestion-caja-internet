using System.Security.Claims;
using Dapper;
using Npgsql;

namespace Caja;

public static partial class Operations
{
    private const string TicketFields = """
        SELECT id, code, type, box_id AS boxId, manager_id AS managerId, cashier_id AS cashierId,
               created_at AS createdAt, attended_at AS attendedAt,
        """;
    private const string TicketSelect = TicketFields + " status FROM ops_tickets";
    private const string TicketListSelect = TicketFields + """
         CASE WHEN status='EN_ATENCION' AND NOT EXISTS(
                SELECT 1 FROM ops_boxes b JOIN auth_sessions s ON s.id=b.open_session_id
                JOIN app_users u ON u.id=s.user_id
                WHERE b.id=t.box_id AND u.status='ACTIVE' AND u.role='CAJERO'
                  AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
            ) THEN 'PENDIENTE' ELSE status END AS status
        FROM ops_tickets t
        """;

    private const string VisibleTickets = """
         WHERE (@id::integer IS NULL OR id=@id) AND
             (@role='ADMIN' OR (@role='GESTOR' AND manager_id=@actorId) OR (@role='CAJERO' AND cashier_id=@actorId))
         ORDER BY id DESC
        """;

    private static async Task<IResult> ListTickets(ClaimsPrincipal user, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        return Results.Ok(await db.QueryAsync<TicketView>(TicketListSelect + "\n" + VisibleTickets,
            new { id = (int?)null, role = user.Role(), actorId = user.ActorId() }));
    }

    private static async Task<IResult> GetTicket(int id, ClaimsPrincipal user, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        var ticket = await db.QuerySingleOrDefaultAsync<TicketView>(TicketListSelect + "\n" + VisibleTickets,
            new { id, role = user.Role(), actorId = user.ActorId() });
        return Results.Ok(ticket ?? throw new ApiError(404, "Turno no encontrado."));
    }

    private static Task<IResult> CreateTicket(TicketInput input, ClaimsPrincipal user, NpgsqlDataSource source) =>
        InTransaction<IResult>(source, async (db, tx) =>
        {
            var type = TicketRules.RequireType(input.Type);
            var managerId = user.ActorId();
            await LockBox(db, tx, input.BoxId);
            await RequireAssignedCashier(db, tx, input.BoxId, input.CashierId, 400);
            var id = await db.ExecuteScalarAsync<int>("""
                INSERT INTO ops_tickets(code,type,box_id,manager_id,cashier_id)
                VALUES (ops_next_ticket_code(@type,(CURRENT_TIMESTAMP AT TIME ZONE @zone)::date),
                        @type,@boxId,@managerId,@cashierId) RETURNING id
                """, new { type, input.BoxId, managerId, input.CashierId, zone = TicketRules.BusinessTimeZone }, tx);
            return Results.Created($"/api/tickets/{id}", new { id });
        });

    // Bloquea las cajas por ID antes de bloquear el turno.
    private static async Task<(BoxLock Box, TicketView Ticket)> LockTicket(
        NpgsqlConnection db, NpgsqlTransaction tx, int id, int? destination = null)
    {
        var original = await db.QuerySingleOrDefaultAsync<int?>(
            "SELECT box_id FROM ops_tickets WHERE id=@id", new { id }, tx)
            ?? throw new ApiError(404, "Turno no encontrado.");
        var ids = new[] { original, destination ?? original }.Distinct().OrderBy(value => value);
        BoxLock? originalBox = null;
        foreach (var boxId in ids)
        {
            var locked = await LockBox(db, tx, boxId);
            if (boxId == original) originalBox = locked;
        }
        var ticket = await db.QuerySingleAsync<TicketView>(TicketSelect + " WHERE id=@id FOR UPDATE", new { id }, tx);
        if (ticket.BoxId != original) throw new ApiError(409, "El turno cambió de caja. Actualiza la lista.");
        var box = originalBox!;
        if (ticket.Status == TicketRules.InProgress && await LiveOperator(db, tx, box.SessionId) is null)
        {
            await RequeueInProgress(db, tx, box.Id);
            await db.ExecuteAsync("UPDATE ops_boxes SET open_session_id=NULL WHERE id=@id", new { id = box.Id }, tx);
            ticket = ticket with { Status = TicketRules.Pending };
            box = box with { SessionId = null };
        }
        return (box, ticket);
    }

    private static void RequireCreator(TicketView ticket, int managerId)
    {
        if (ticket.ManagerId != managerId) throw new ApiError(403, "El turno pertenece a otro gestor.");
    }

    private static Task<IResult> EditTicket(int id, TicketInput input, ClaimsPrincipal user, NpgsqlDataSource source) =>
        InTransaction<IResult>(source, async (db, tx) =>
        {
            var type = TicketRules.RequireType(input.Type);
            var (_, ticket) = await LockTicket(db, tx, id, input.BoxId);
            RequireCreator(ticket, user.ActorId());
            TicketRules.RequirePending(ticket.Status);
            await RequireAssignedCashier(db, tx, input.BoxId, input.CashierId, 400);
            await db.ExecuteAsync("""
                UPDATE ops_tickets
                SET code=CASE WHEN type<>@type THEN ops_next_ticket_code(@type,business_date) ELSE code END,
                    type=@type, box_id=@boxId, cashier_id=@cashierId
                WHERE id=@id
                """, new { id, type, input.BoxId, input.CashierId }, tx);
            return Results.NoContent();
        });

    private static Task<IResult> CancelTicket(int id, ClaimsPrincipal user, NpgsqlDataSource source) =>
        InTransaction<IResult>(source, async (db, tx) =>
        {
            var (_, ticket) = await LockTicket(db, tx, id);
            RequireCreator(ticket, user.ActorId());
            TicketRules.RequirePending(ticket.Status);
            await db.ExecuteAsync("UPDATE ops_tickets SET status='CANCELADO' WHERE id=@id", new { id }, tx);
            return Results.NoContent();
        });

    private static Task<IResult> StartTicket(int id, ClaimsPrincipal user, NpgsqlDataSource source) =>
        InTransaction<IResult>(source, async (db, tx) =>
        {
            var cashierId = user.ActorId();
            var (box, ticket) = await LockTicket(db, tx, id);
            if (ticket.CashierId != cashierId) throw new ApiError(403, "El turno pertenece a otro cajero.");
            await RequireOperator(db, tx, box, cashierId, SessionId(user));
            TicketRules.RequirePending(ticket.Status);
            var busy = await db.ExecuteScalarAsync<bool>("""
                SELECT EXISTS(SELECT 1 FROM ops_tickets WHERE box_id=@boxId AND status='EN_ATENCION')
                """, new { boxId = box.Id }, tx);
            if (busy) throw new ApiError(409, "Finaliza el turno en atención antes de iniciar otro.");
            await db.ExecuteAsync("UPDATE ops_tickets SET status='EN_ATENCION' WHERE id=@id", new { id }, tx);
            return Results.NoContent();
        });

    public static async Task CompleteTicketAsync(
        NpgsqlConnection db, NpgsqlTransaction tx, int ticketId, int cashierId, string type, Guid sessionId)
    {
        var (box, ticket) = await LockTicket(db, tx, ticketId);
        if (ticket.CashierId != cashierId) throw new ApiError(403, "El turno pertenece a otro cajero.");
        await RequireOperator(db, tx, box, cashierId, sessionId);
        TicketRules.RequireProcess(ticket.Status, ticket.Type, type);
        await db.ExecuteAsync("""
            UPDATE ops_tickets SET status='ATENDIDO', attended_at=clock_timestamp() WHERE id=@ticketId
            """, new { ticketId }, tx);
    }
}
