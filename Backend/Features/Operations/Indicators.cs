using System.Globalization;
using System.Security.Claims;
using Dapper;
using Npgsql;

namespace Caja;

public static partial class Operations
{
    public record PendingUser(int Id, string Username);
    public record SessionCounts(int ActiveSessions, int InactiveSessions, int BlockedUsers);
    public record Metric(string Dimension, int Id, string Name, int Assigned, int Attended);

    private static async Task<IResult> Welcome(ClaimsPrincipal user, NpgsqlDataSource source)
    {
        var role = user.Role();
        var actorId = user.ActorId();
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
        IEnumerable<PendingUser> pendingUsers = role == "GESTOR"
            ? await db.QueryAsync<PendingUser>("""
                SELECT id, username FROM app_users WHERE created_by=@actorId AND status='PENDING' ORDER BY username
                """, new { actorId })
            : Array.Empty<PendingUser>();
        return Results.Ok(new { attendedToday, pendingUsers });
    }

    private static DateOnly ReadDate(string? value, DateOnly fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return day;
        throw new ApiError(400, "La fecha debe tener formato AAAA-MM-DD.");
    }

    private static async Task<IResult> Dashboard(string? from, string? to, NpgsqlDataSource source)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TicketRules.BusinessTimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        var end = ReadDate(to, today);
        var start = ReadDate(from, end);
        if (start > end || end == DateOnly.MaxValue) throw new ApiError(400, "Revisa el rango de fechas.");
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(start.ToDateTime(TimeOnly.MinValue), zone);
        var endUtc = TimeZoneInfo.ConvertTimeToUtc(end.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);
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

        var metrics = await db.QueryAsync<Metric>("""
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
        var byDimension = metrics.ToLookup(m => m.Dimension, m => new { m.Id, m.Name, m.Assigned, m.Attended });
        return Results.Ok(new
        {
            sessions.ActiveSessions, sessions.InactiveSessions, sessions.BlockedUsers,
            Boxes = byDimension["box"], Cashiers = byDimension["cashier"], Managers = byDimension["manager"]
        });
    }
}
