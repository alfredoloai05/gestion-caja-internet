using Dapper;
using Npgsql;

namespace Caja;

internal sealed class PgOperationsTransaction(NpgsqlConnection db, NpgsqlTransaction tx) : IOperationsTransaction
{
    public Task<LockedBox?> LockBox(int id) => db.QuerySingleOrDefaultAsync<LockedBox>("""
        SELECT id, open_session_id AS sessionId FROM ops_boxes WHERE id=@id AND active FOR UPDATE
        """, new { id }, tx);

    public Task<LockedBox?> LockOpenBox(Guid sessionId) => db.QueryFirstOrDefaultAsync<LockedBox>("""
        SELECT id, open_session_id AS sessionId FROM ops_boxes
        WHERE active AND open_session_id=@sessionId ORDER BY id LIMIT 1 FOR UPDATE
        """, new { sessionId }, tx);

    public Task<int?> LiveOperator(Guid? sessionId) => db.QuerySingleOrDefaultAsync<int?>("""
        SELECT s.user_id FROM auth_sessions s JOIN app_users u ON u.id=s.user_id
        WHERE s.id=@sessionId AND s.revoked_at IS NULL AND s.expires_at > clock_timestamp()
          AND u.status='ACTIVE' AND u.role='CAJERO'
        """, new { sessionId }, tx);

    public Task<bool> LiveSession(Guid sessionId, int cashierId) => db.ExecuteScalarAsync<bool>("""
        SELECT EXISTS (SELECT 1 FROM auth_sessions s JOIN app_users u ON u.id=s.user_id
            WHERE s.id=@sessionId AND s.user_id=@cashierId AND s.revoked_at IS NULL
              AND s.expires_at > clock_timestamp() AND u.status='ACTIVE' AND u.role='CAJERO')
        """, new { sessionId, cashierId }, tx);

    public Task ClearSession(int id) =>
        db.ExecuteAsync("UPDATE ops_boxes SET open_session_id=NULL WHERE id=@id", new { id }, tx);

    public Task SetSession(int id, Guid sessionId) =>
        db.ExecuteAsync("UPDATE ops_boxes SET open_session_id=@sessionId WHERE id=@id", new { id, sessionId }, tx);

    public Task RequeueInProgress(int boxId) => db.ExecuteAsync("""
        UPDATE ops_tickets SET status='PENDIENTE' WHERE box_id=@boxId AND status='EN_ATENCION'
        """, new { boxId }, tx);

    public Task<bool> HasUnfinishedTickets(int boxId) => db.ExecuteScalarAsync<bool>("""
        SELECT EXISTS(SELECT 1 FROM ops_tickets WHERE box_id=@boxId AND status IN ('PENDIENTE','EN_ATENCION'))
        """, new { boxId }, tx);

    public Task DeactivateBox(int id) =>
        db.ExecuteAsync("UPDATE ops_boxes SET active=false,open_session_id=NULL WHERE id=@id", new { id }, tx);

    public Task<int> CountActiveCashiers(int[] cashierIds) => db.ExecuteScalarAsync<int>("""
        SELECT count(*)::int FROM app_users WHERE id=ANY(@cashierIds) AND role='CAJERO' AND status='ACTIVE'
        """, new { cashierIds }, tx);

    public Task<bool> HasTicketsOutsideAssignment(int id, int[] cashierIds) => db.ExecuteScalarAsync<bool>("""
        SELECT EXISTS(SELECT 1 FROM ops_tickets
            WHERE box_id=@id AND status IN ('PENDIENTE','EN_ATENCION') AND NOT (cashier_id=ANY(@cashierIds)))
        """, new { id, cashierIds }, tx);

    public async Task SetAssignment(int id, int[] cashierIds)
    {
        await db.ExecuteAsync("UPDATE ops_box_cashiers SET slot=NULL WHERE box_id=@id AND slot IS NOT NULL", new { id }, tx);
        await db.ExecuteAsync("""
            INSERT INTO ops_box_cashiers(box_id,cashier_id,slot)
            SELECT @id, c.cashier_id, c.position::smallint
            FROM unnest(@cashierIds::integer[]) WITH ORDINALITY AS c(cashier_id, position)
            ON CONFLICT (box_id, cashier_id) DO UPDATE SET slot=EXCLUDED.slot
            """, new { id, cashierIds }, tx);
    }

    public Task<bool> AssignedCashier(int boxId, int cashierId) => db.ExecuteScalarAsync<bool>("""
        SELECT EXISTS(SELECT 1 FROM ops_box_cashiers bc JOIN app_users u ON u.id=bc.cashier_id
            WHERE bc.box_id=@boxId AND bc.slot IS NOT NULL AND bc.cashier_id=@cashierId
              AND u.role='CAJERO' AND u.status='ACTIVE')
        """, new { boxId, cashierId }, tx);

    public Task<int?> TicketBox(int id) =>
        db.QuerySingleOrDefaultAsync<int?>("SELECT box_id FROM ops_tickets WHERE id=@id", new { id }, tx);

    public Task<TicketView> LockTicket(int id) =>
        db.QuerySingleAsync<TicketView>(PgOperationsStore.TicketFields + " status FROM ops_tickets WHERE id=@id FOR UPDATE", new { id }, tx);

    public Task<int> CreateTicket(TicketInput input, string type, int managerId) => db.ExecuteScalarAsync<int>("""
        INSERT INTO ops_tickets(code,type,box_id,manager_id,cashier_id)
        VALUES (ops_next_ticket_code(@type,(CURRENT_TIMESTAMP AT TIME ZONE @zone)::date),
                @type,@boxId,@managerId,@cashierId) RETURNING id
        """, new { type, input.BoxId, managerId, input.CashierId, zone = TicketRules.BusinessTimeZone }, tx);

    public Task EditTicket(int id, TicketInput input, string type) => db.ExecuteAsync("""
        UPDATE ops_tickets
        SET code=CASE WHEN type<>@type THEN ops_next_ticket_code(@type,business_date) ELSE code END,
            type=@type, box_id=@boxId, cashier_id=@cashierId
        WHERE id=@id
        """, new { id, type, input.BoxId, input.CashierId }, tx);

    public Task SetTicketStatus(int id, string status) =>
        db.ExecuteAsync("UPDATE ops_tickets SET status=@status WHERE id=@id", new { id, status }, tx);

    public Task<bool> HasTicketInProgress(int boxId) => db.ExecuteScalarAsync<bool>("""
        SELECT EXISTS(SELECT 1 FROM ops_tickets WHERE box_id=@boxId AND status='EN_ATENCION')
        """, new { boxId }, tx);

    public Task CompleteTicket(int ticketId) => db.ExecuteAsync("""
        UPDATE ops_tickets SET status='ATENDIDO', attended_at=clock_timestamp() WHERE id=@ticketId
        """, new { ticketId }, tx);
}
