using System.Security.Claims;
using Dapper;
using Npgsql;

namespace Caja;

internal static class Clients
{
    private const string SelectClient = """
        SELECT
        c.id, c.user_id AS UserId, c.first_name AS FirstName, c.last_name AS LastName,
        u.identification_enc AS IdentificationCipher, u.email_enc AS EmailCipher,
        c.phone, c.address, c.address_reference AS AddressReference, (u.status='ACTIVE') AS active
        FROM clients c JOIN app_users u ON u.id=c.user_id
        """;

    private sealed record Stored(int Id, int UserId, string FirstName, string LastName, string IdentificationCipher,
        string EmailCipher, string Phone, string Address, string AddressReference, bool Active);

    internal sealed record View(int Id, string FirstName, string LastName, string Identification, string Email,
        string Phone, string Address, string AddressReference, bool Active);

    private static View Reveal(Stored row, Privacy privacy) =>
        new(row.Id, row.FirstName, row.LastName, privacy.Decrypt(row.IdentificationCipher), privacy.Decrypt(row.EmailCipher),
            row.Phone, row.Address, row.AddressReference, row.Active);

    public static async Task<IResult> List(string? identification, NpgsqlDataSource source, Privacy privacy)
    {
        await using var db = await source.OpenConnectionAsync();
        string? lookup = identification is null ? null : privacy.BlindIndex(BusinessRules.Document(identification));
        var rows = await db.QueryAsync<Stored>($"""
            {SelectClient}
            WHERE (@lookup::text IS NULL OR u.identification_idx = @lookup)
            ORDER BY c.last_name, c.first_name, c.id
            """, new { lookup });
        return Results.Ok(rows.Select(row => Reveal(row, privacy)));
    }

    public static async Task<IResult> Get(int id, NpgsqlDataSource source, Privacy privacy)
    {
        await using var db = await source.OpenConnectionAsync();
        var row = await db.QuerySingleOrDefaultAsync<Stored>($"{SelectClient} WHERE c.id=@id", new { id });
        if (row is null) throw new ApiError(404, "Cliente no encontrado.");
        return Results.Ok(Reveal(row, privacy));
    }

    public static async Task<IResult> Create(ClientInput input, ClaimsPrincipal actor, NpgsqlDataSource source,
        Privacy privacy, CustomerIdentity accounts)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await Operations.RequireOpenBoxAsync(db, tx, actor.ActorId(), Operations.SessionId(actor));
        var row = await Insert(db, tx, input, privacy, accounts, actor.ActorId());
        await tx.CommitAsync();
        return Results.Created($"/api/clients/{row.Id}", row);
    }

    public static async Task<IResult> Import(ClientInput?[] rows, ClaimsPrincipal actor, NpgsqlDataSource source,
        Privacy privacy, CustomerIdentity accounts)
    {
        if (rows.Length is < 1 or > 1000)
            throw new ApiError(400, "Envía entre 1 y 1000 clientes por archivo.");
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await Operations.RequireOpenBoxAsync(db, tx, actor.ActorId(), Operations.SessionId(actor));
        for (var i = 0; i < rows.Length; i++)
        {
            try
            {
                var input = rows[i] ?? throw new ApiError(400, "Fila vacía.");
                await Insert(db, tx, input, privacy, accounts, actor.ActorId());
            }
            catch (DomainRuleException ex)
            {
                throw new ApiError(400, $"Fila {i + 2}: {ex.Message}");
            }
            catch (ApiError ex)
            {
                throw new ApiError(ex.StatusCode, $"Fila {i + 2}: {ex.Message}");
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw new ApiError(409, $"Fila {i + 2}: la identificación o el correo ya está registrado.");
            }
        }
        await tx.CommitAsync();
        return Results.Ok(new { imported = rows.Length });
    }

    private static async Task<View> Insert(NpgsqlConnection db, NpgsqlTransaction tx, ClientInput raw,
        Privacy privacy, CustomerIdentity accounts, int actorId)
    {
        var input = BusinessRules.Normalize(raw);
        var userId = await accounts.CreateAsync(db, tx, input.Identification!, input.Email!, actorId);
        bool active = input.Active ?? true;
        if (!active) await accounts.UpdateAsync(db, tx, userId, input.Identification!, input.Email!, false);

        var values = new DynamicParameters(input);
        values.Add("userId", userId);
        var id = await db.QuerySingleAsync<int>("""
            INSERT INTO clients(user_id,first_name,last_name,phone,address,address_reference)
            VALUES (@userId,@FirstName,@LastName,@Phone,@Address,@AddressReference) RETURNING id
            """, values, tx);
        return Reveal(await Lock(db, tx, id), privacy);
    }

    public static async Task<IResult> Update(int id, ClientInput raw, ClaimsPrincipal actor, NpgsqlDataSource source,
        Privacy privacy, CustomerIdentity accounts)
    {
        var input = BusinessRules.Normalize(raw);
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await Operations.RequireOpenBoxAsync(db, tx, actor.ActorId(), Operations.SessionId(actor));
        var row = await Lock(db, tx, id);
        var values = new DynamicParameters(input);
        values.Add("id", id);
        await accounts.UpdateAsync(db, tx, row.UserId, input.Identification!, input.Email!, input.Active ?? row.Active);

        await db.ExecuteAsync("""
            UPDATE clients SET first_name=@FirstName,last_name=@LastName,phone=@Phone,address=@Address,
                address_reference=@AddressReference WHERE id=@id
            """, values, tx);
        var updated = await Lock(db, tx, id);
        await tx.CommitAsync();
        return Results.Ok(Reveal(updated, privacy));
    }

    public static async Task<IResult> Remove(int id, ClaimsPrincipal actor, NpgsqlDataSource source,
        Privacy privacy, CustomerIdentity accounts)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await Operations.RequireOpenBoxAsync(db, tx, actor.ActorId(), Operations.SessionId(actor));
        var row = await Lock(db, tx, id);
        await accounts.UpdateAsync(db, tx, row.UserId, privacy.Decrypt(row.IdentificationCipher), privacy.Decrypt(row.EmailCipher), false);
        await tx.CommitAsync();
        return Results.NoContent();
    }

    private static async Task<Stored> Lock(NpgsqlConnection db, NpgsqlTransaction tx, int id) =>
        await db.QuerySingleOrDefaultAsync<Stored>($"{SelectClient} WHERE c.id=@id FOR UPDATE", new { id }, tx)
        ?? throw new ApiError(404, "Cliente no encontrado.");
}
