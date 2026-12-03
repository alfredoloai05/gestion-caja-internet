using Dapper;
using Npgsql;

namespace Caja;

internal sealed class PgIndicatorQueries(NpgsqlDataSource source) : IIndicatorQueries
{
    public async Task<WelcomeView> Welcome(string role, int actorId)
    {
        await using var db = await source.OpenConnectionAsync();
        var attendedToday = await db.ExecuteScalarAsync<int>("""
            SELECT count(*)::int FROM ops_tickets t
            WHERE attended_at >= (date_trunc('day', now() AT TIME ZONE @zone) AT TIME ZONE @zone)
              AND attended_at <= clock_timestamp()
              AND (@role='ADMIN' OR (@role='GESTOR' AND manager_id=@actorId)
                   OR (@role='CAJERO' AND cashier_id=@actorId)
                   OR (@role='CLIENTE' AND EXISTS(
                       SELECT 1 FROM ticket_clients tc JOIN clients c ON c.id=tc.client_id
                       WHERE tc.turn_id=t.id AND c.user_id=@actorId)))
            """, new { role, actorId, zone = TicketRules.BusinessTimeZone });
        var pendingUsers = role == "GESTOR"
            ? await db.QueryAsync<PendingUser>("""
                SELECT id, username FROM app_users WHERE created_by=@actorId AND status='PENDING' ORDER BY username
                """, new { actorId })
            : Array.Empty<PendingUser>();
        return new(attendedToday, pendingUsers);
    }

    public async Task<(SessionCounts, IEnumerable<ActivityMetric>)> Dashboard(DateTime startUtc, DateTime endUtc)
    {
        await using var db = await source.OpenConnectionAsync();
        var sessions = await db.QuerySingleAsync<SessionCounts>("""
            WITH users_and_sessions AS (
                SELECT u.status, u.status='ACTIVE' AND EXISTS (
                    SELECT 1 FROM auth_sessions s WHERE s.user_id=u.id
                    AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()) AS online
                FROM app_users u WHERE u.status<>'DELETED'
            )
            SELECT count(*) FILTER (WHERE online)::int AS activeSessions,
                   count(*) FILTER (WHERE NOT online)::int AS inactiveSessions,
                   count(*) FILTER (WHERE status='BLOCKED')::int AS blockedUsers
            FROM users_and_sessions
            """);
        var metrics = await db.QueryAsync<ActivityMetric>("""
            WITH affected AS (
                SELECT d.dimension, d.id,
                    count(*) FILTER (WHERE t.created_at >= @startUtc AND t.created_at < @endUtc)::int AS assigned,
                    count(*) FILTER (WHERE t.attended_at >= @startUtc AND t.attended_at < @endUtc)::int AS attended
                FROM ops_tickets t
                CROSS JOIN LATERAL (VALUES ('box',t.box_id),('cashier',t.cashier_id),('manager',t.manager_id)) d(dimension,id)
                WHERE (t.created_at >= @startUtc AND t.created_at < @endUtc)
                   OR (t.attended_at >= @startUtc AND t.attended_at < @endUtc)
                GROUP BY d.dimension, d.id
            ), entities AS (
                SELECT 'box' AS dimension, id, name::text AS name, active AS show_empty FROM ops_boxes
                UNION ALL SELECT 'cashier', id, username, role='CAJERO' AND status<>'DELETED' FROM app_users
                UNION ALL SELECT 'manager', id, username, role='GESTOR' AND status<>'DELETED' FROM app_users
            )
            SELECT e.dimension, e.id, e.name, coalesce(a.assigned,0) AS assigned, coalesce(a.attended,0) AS attended
            FROM entities e LEFT JOIN affected a ON a.dimension=e.dimension AND a.id=e.id
            WHERE e.show_empty OR a.id IS NOT NULL ORDER BY e.name, e.id
            """, new { startUtc, endUtc });
        return (sessions, metrics);
    }
}
