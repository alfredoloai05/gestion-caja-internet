using System.Security.Claims;
using Dapper;
using Npgsql;

namespace Caja;

public static partial class Operations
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

    private static async Task<IResult> ListBoxes(ClaimsPrincipal user, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        return Results.Ok(await db.QueryAsync<BoxView>(BoxQuery,
            new { id = (int?)null, role = user.Role(), actorId = user.ActorId(), sessionId = SessionId(user) }));
    }

    private static async Task<IResult> GetBox(int id, ClaimsPrincipal user, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        var box = await db.QuerySingleOrDefaultAsync<BoxView>(BoxQuery,
            new { id, role = user.Role(), actorId = user.ActorId(), sessionId = SessionId(user) });
        return Results.Ok(box ?? throw new ApiError(404, "Caja no encontrada."));
    }

    private static string ValidateName(string? raw)
    {
        var name = raw?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 80)
            throw new ApiError(400, "El nombre de la caja debe tener entre 1 y 80 caracteres.");
        return name;
    }

    private static async Task<IResult> CreateBox(BoxInput input, NpgsqlDataSource source)
    {
        var name = ValidateName(input.Name);
        await using var db = await source.OpenConnectionAsync();
        var id = await db.ExecuteScalarAsync<int>("INSERT INTO ops_boxes(name) VALUES (@name) RETURNING id", new { name });
        return Results.Created($"/api/boxes/{id}", new { id });
    }

    private static async Task<IResult> RenameBox(int id, BoxInput input, NpgsqlDataSource source)
    {
        var name = ValidateName(input.Name);
        await using var db = await source.OpenConnectionAsync();
        if (await db.ExecuteAsync("UPDATE ops_boxes SET name=@name WHERE id=@id AND active", new { id, name }) == 0)
            throw new ApiError(404, "Caja no encontrada.");
        return Results.NoContent();
    }

    private static async Task<int?> LiveOperator(NpgsqlConnection db, NpgsqlTransaction tx, Guid? sessionId) =>
        await db.QuerySingleOrDefaultAsync<int?>("""
            SELECT s.user_id FROM auth_sessions s JOIN app_users u ON u.id=s.user_id
            WHERE s.id=@sessionId AND s.revoked_at IS NULL AND s.expires_at > clock_timestamp()
              AND u.status='ACTIVE' AND u.role='CAJERO'
            """, new { sessionId }, tx);

    private static Task<int> RequeueInProgress(NpgsqlConnection db, NpgsqlTransaction tx, int boxId) =>
        db.ExecuteAsync("""
            UPDATE ops_tickets SET status='PENDIENTE' WHERE box_id=@boxId AND status='EN_ATENCION'
            """, new { boxId }, tx);

    private static Task<IResult> DeleteBox(int id, NpgsqlDataSource source) =>
        InTransaction<IResult>(source, async (db, tx) =>
        {
            var box = await LockBox(db, tx, id);
            if (await LiveOperator(db, tx, box.SessionId) is not null)
                throw new ApiError(409, "Cierra la caja antes de desactivarla.");
            var work = await db.ExecuteScalarAsync<bool>("""
                SELECT EXISTS(SELECT 1 FROM ops_tickets WHERE box_id=@id AND status IN ('PENDIENTE','EN_ATENCION'))
                """, new { id }, tx);
            if (work) throw new ApiError(409, "Reasigna o cancela los turnos abiertos antes de desactivar la caja.");
            await db.ExecuteAsync("UPDATE ops_boxes SET active=false,open_session_id=NULL WHERE id=@id", new { id }, tx);
            return Results.NoContent();
        });

    private static Task<IResult> AssignCashiers(int id, CashierAssignment request, NpgsqlDataSource source) =>
        InTransaction<IResult>(source, async (db, tx) =>
        {
            var cashierIds = request.CashierIds;
            if (cashierIds is null || cashierIds.Length > 2 || cashierIds.Distinct().Count() != cashierIds.Length)
                throw new ApiError(400, "Asigna hasta dos cajeros distintos por caja.");

            var box = await LockBox(db, tx, id);
            var operatorId = await LiveOperator(db, tx, box.SessionId);
            if (operatorId.HasValue && !cashierIds.Contains(operatorId.Value))
                throw new ApiError(409, "El cajero tiene la caja abierta.");
            if (!operatorId.HasValue && box.SessionId.HasValue)
            {
                await RequeueInProgress(db, tx, id);
                await db.ExecuteAsync("UPDATE ops_boxes SET open_session_id=NULL WHERE id=@id", new { id }, tx);
            }
            var valid = await db.ExecuteScalarAsync<int>("""
                SELECT count(*)::int FROM app_users WHERE id=ANY(@cashierIds) AND role='CAJERO' AND status='ACTIVE'
                """, new { cashierIds }, tx);
            if (valid != cashierIds.Length) throw new ApiError(400, "Selecciona únicamente cajeros activos.");
            var orphaned = await db.ExecuteScalarAsync<bool>("""
                SELECT EXISTS(SELECT 1 FROM ops_tickets
                    WHERE box_id=@id AND status IN ('PENDIENTE','EN_ATENCION') AND NOT (cashier_id=ANY(@cashierIds)))
                """, new { id, cashierIds }, tx);
            if (orphaned) throw new ApiError(409, "Reasigna los turnos pendientes de los cajeros que deseas retirar.");
            await db.ExecuteAsync("UPDATE ops_box_cashiers SET slot=NULL WHERE box_id=@id AND slot IS NOT NULL", new { id }, tx);
            await db.ExecuteAsync("""
                INSERT INTO ops_box_cashiers(box_id,cashier_id,slot)
                SELECT @id, c.cashier_id, c.position::smallint
                FROM unnest(@cashierIds::integer[]) WITH ORDINALITY AS c(cashier_id, position)
                ON CONFLICT (box_id, cashier_id) DO UPDATE SET slot=EXCLUDED.slot
                """, new { id, cashierIds }, tx);
            return Results.NoContent();
        });

    private static Task<IResult> OpenBox(int id, ClaimsPrincipal user, NpgsqlDataSource source) =>
        InTransaction<IResult>(source, async (db, tx) =>
        {
            var cashierId = user.ActorId();
            var sessionId = SessionId(user);
            var box = await LockBox(db, tx, id);
            await RequireAssignedCashier(db, tx, id, cashierId, 403);
            var operatorId = await LiveOperator(db, tx, box.SessionId);
            if (operatorId.HasValue && box.SessionId != sessionId)
                throw new ApiError(409, "La caja está abierta en otra sesión.");
            if (!await db.ExecuteScalarAsync<bool>(LiveSession, new { sessionId, cashierId }, tx))
                throw new ApiError(401, "La sesión ha caducado.");
            if (box.SessionId != sessionId)
            {
                await RequeueInProgress(db, tx, id);
                await db.ExecuteAsync("UPDATE ops_boxes SET open_session_id=@sessionId WHERE id=@id", new { id, sessionId }, tx);
            }
            return Results.NoContent();
        });

    private static Task<IResult> CloseBox(int id, ClaimsPrincipal user, NpgsqlDataSource source) =>
        InTransaction<IResult>(source, async (db, tx) =>
        {
            var box = await LockBox(db, tx, id);
            await RequireOperator(db, tx, box, user.ActorId(), SessionId(user));
            await RequeueInProgress(db, tx, id);
            await db.ExecuteAsync("UPDATE ops_boxes SET open_session_id=NULL WHERE id=@id", new { id }, tx);
            return Results.NoContent();
        });

    private static async Task RequireAssignedCashier(NpgsqlConnection db, NpgsqlTransaction tx, int boxId, int cashierId, int errorCode)
    {
        var assigned = await db.ExecuteScalarAsync<bool>("""
            SELECT EXISTS(SELECT 1 FROM ops_box_cashiers bc JOIN app_users u ON u.id=bc.cashier_id
                WHERE bc.box_id=@boxId AND bc.slot IS NOT NULL AND bc.cashier_id=@cashierId AND u.role='CAJERO' AND u.status='ACTIVE')
            """, new { boxId, cashierId }, tx);
        if (!assigned) throw new ApiError(errorCode, "El cajero no está activo o no está asignado a la caja.");
    }
}
