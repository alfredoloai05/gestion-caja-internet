using System.Security.Claims;
using Dapper;
using Npgsql;

namespace Caja;

public static partial class Operations
{
    public record BoxInput(string? Name);
    public record CashierAssignment(int[]? CashierIds);
    public record TicketInput(int BoxId, int CashierId, string? Type);
    public sealed class BoxView
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
        public bool Active { get; init; }
        public int[] CashierIds { get; init; } = [];
        public int? OperatorId { get; init; }
        public bool OwnedBySession { get; init; }
    }
    public record TicketView(int Id, string Code, string Type, int BoxId, int ManagerId, int CashierId,
        DateTime CreatedAt, DateTime? AttendedAt, string Status);

    public static void MapOperations(this WebApplication app)
    {
        var boxes = app.MapGroup("/api/boxes").WithTags("Cajas");
        boxes.MapGet("", ListBoxes).RequireAuthorization(p => p.RequireRole("ADMIN", "GESTOR", "CAJERO"));
        boxes.MapGet("/{id:int}", GetBox).RequireAuthorization(p => p.RequireRole("ADMIN", "GESTOR", "CAJERO"));
        boxes.MapPost("", CreateBox).RequireAuthorization(p => p.RequireRole("ADMIN"));
        boxes.MapPut("/{id:int}", RenameBox).RequireAuthorization(p => p.RequireRole("ADMIN"));
        boxes.MapDelete("/{id:int}", DeleteBox).RequireAuthorization(p => p.RequireRole("ADMIN"));
        boxes.MapPut("/{id:int}/cashiers", AssignCashiers).RequireAuthorization(p => p.RequireRole("GESTOR"));
        boxes.MapPost("/{id:int}/open", OpenBox).RequireAuthorization(p => p.RequireRole("CAJERO"));
        boxes.MapPost("/{id:int}/close", CloseBox).RequireAuthorization(p => p.RequireRole("CAJERO"));

        var tickets = app.MapGroup("/api/tickets").WithTags("Turnos");
        tickets.MapGet("", ListTickets).RequireAuthorization(p => p.RequireRole("ADMIN", "GESTOR", "CAJERO"));
        tickets.MapGet("/{id:int}", GetTicket).RequireAuthorization(p => p.RequireRole("ADMIN", "GESTOR", "CAJERO"));
        tickets.MapPost("", CreateTicket).RequireAuthorization(p => p.RequireRole("GESTOR"));
        tickets.MapPut("/{id:int}", EditTicket).RequireAuthorization(p => p.RequireRole("GESTOR"));
        tickets.MapDelete("/{id:int}", CancelTicket).RequireAuthorization(p => p.RequireRole("GESTOR"));
        tickets.MapPost("/{id:int}/start", StartTicket).RequireAuthorization(p => p.RequireRole("CAJERO"));

        app.MapGet("/api/welcome", Welcome).WithTags("Indicadores").RequireAuthorization();
        app.MapGet("/api/dashboard", Dashboard).WithTags("Indicadores")
            .RequireAuthorization(p => p.RequireRole("ADMIN"));
    }

    public static Guid SessionId(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue("sid"), out var id)
            ? id : throw new ApiError(401, "La sesión no es válida.");

    private static async Task<T> InTransaction<T>(NpgsqlDataSource source, Func<NpgsqlConnection, NpgsqlTransaction, Task<T>> work)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var result = await work(db, tx);
        await tx.CommitAsync();
        return result;
    }

    private record BoxLock(int Id, Guid? SessionId);
    private static async Task<BoxLock> LockBox(NpgsqlConnection db, NpgsqlTransaction tx, int id)
    {
        var box = await db.QuerySingleOrDefaultAsync<BoxLock>("""
            SELECT id, open_session_id AS sessionId FROM ops_boxes
            WHERE id = @id AND active FOR UPDATE
            """, new { id }, tx);
        return box ?? throw new ApiError(404, "Caja no encontrada.");
    }

    private const string LiveSession = """
        SELECT EXISTS (SELECT 1 FROM auth_sessions s JOIN app_users u ON u.id=s.user_id
            WHERE s.id=@sessionId AND s.user_id=@cashierId AND s.revoked_at IS NULL
              AND s.expires_at > clock_timestamp() AND u.status='ACTIVE' AND u.role='CAJERO')
        """;

    private static async Task RequireOperator(NpgsqlConnection db, NpgsqlTransaction tx, BoxLock box, int cashierId, Guid sessionId)
    {
        if (box.SessionId != sessionId || !await db.ExecuteScalarAsync<bool>(
            LiveSession, new { sessionId, cashierId }, tx))
            throw new ApiError(409, "Abre la caja con tu sesión para realizar esta operación.");
    }

    public static async Task RequireBoxSessionAsync(NpgsqlConnection db, NpgsqlTransaction tx,
        int boxId, int actorId, Guid sessionId)
    {
        var box = await LockBox(db, tx, boxId);
        await RequireOperator(db, tx, box, actorId, sessionId);
    }

    public static async Task RequireOpenBoxAsync(NpgsqlConnection db, NpgsqlTransaction tx, int actorId, Guid sessionId)
    {
        var box = await db.QueryFirstOrDefaultAsync<BoxLock>("""
            SELECT id, open_session_id AS sessionId FROM ops_boxes
            WHERE active AND open_session_id = @sessionId ORDER BY id LIMIT 1 FOR UPDATE
            """, new { sessionId }, tx);
        if (box is null) throw new ApiError(409, "Abre una caja antes de modificar los datos de clientes.");
        await RequireOperator(db, tx, box, actorId, sessionId);
    }
}
