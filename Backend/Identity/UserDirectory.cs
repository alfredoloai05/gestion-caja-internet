using System.Security.Cryptography;
using Dapper;
using Npgsql;

namespace Caja;

internal sealed class UserRow
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string Role { get; set; } = "";
    public string Status { get; set; } = "";
    public string IdentificationEnc { get; set; } = "";
    public string EmailEnc { get; set; } = "";
    public string PasswordHashEnc { get; set; } = "";
    public int? CreatedBy { get; set; }
}

internal sealed class UserDirectory(NpgsqlDataSource source, Privacy privacy)
{
    internal const string Columns = """
        id, username, role, status, identification_enc AS IdentificationEnc, email_enc AS EmailEnc,
        created_by AS CreatedBy
        """;
    internal PublicUser View(UserRow row) => new(row.Id, row.Username, row.Role, row.Status,
        privacy.Decrypt(row.IdentificationEnc), privacy.Decrypt(row.EmailEnc), row.CreatedBy);

    internal async Task<IEnumerable<PublicUser>> ListAsync(int actor, bool admin, int? id = null)
    {
        await using var db = await source.OpenConnectionAsync();
        var rows = await db.QueryAsync<UserRow>($"""
            SELECT {Columns} FROM app_users
            WHERE status <> 'DELETED' AND (@id IS NULL OR id=@id)
              AND (@admin OR created_by=@actor OR (role='CAJERO' AND status='ACTIVE'))
            ORDER BY username
            """, new { id, admin, actor });
        return rows.Select(View).ToArray();
    }

    internal async Task<UserRow> InsertAsync(NpgsqlConnection db, NpgsqlTransaction tx, EditUserInput fields,
        string password, string status, int? creator)
    {
        return await db.QuerySingleAsync<UserRow>($"""
            INSERT INTO app_users
              (username,role,status,password_hash_enc,identification_enc,identification_idx,email_enc,email_idx,created_by)
            VALUES (@Username,@Role,@status,@hash,@identification,@identificationIdx,@email,@emailIdx,@creator)
            RETURNING {Columns}
            """, new
        {
            fields.Username, fields.Role, status, hash = privacy.HashPassword(password),
            identification = privacy.Encrypt(fields.Identification), identificationIdx = privacy.BlindIndex(fields.Identification),
            email = privacy.Encrypt(fields.Email), emailIdx = privacy.BlindIndex(fields.Email), creator
        }, tx);
    }

    internal async Task<IReadOnlyList<PublicUser>> CreateStaffAsync(CreateUserInput[] inputs, int creator, bool admin)
    {
        if (inputs is null || inputs.Length is 0 or > 500)
            throw new ApiError(400, "Envía de 1 a 500 usuarios por carga.");
        var result = new List<PublicUser>();
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        foreach (var input in inputs)
        {
            try
            {
                if (input is null) throw new ApiError(400, "Falta la información del usuario.");
                var fields = IdentityRules.Validate(new(input.Username, input.Role, input.Identification, input.Email));
                IdentityRules.Password(input.Password);
                var row = await InsertAsync(db, tx, fields, input.Password, admin ? "ACTIVE" : "PENDING", creator);
                result.Add(View(row));
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw new ApiError(409, $"Registro {result.Count + 1}: nombre de usuario, identificación o correo ya registrado.");
            }
        }
        await tx.CommitAsync();
        return result;
    }

    private static async Task<UserRow> LockStaffAsync(NpgsqlConnection db, NpgsqlTransaction tx, int id)
    {
        return await db.QuerySingleOrDefaultAsync<UserRow>($"""
            SELECT {Columns} FROM app_users WHERE id=@id AND role IN ('GESTOR','CAJERO') AND status<>'DELETED' FOR UPDATE
            """, new { id }, tx) ?? throw new ApiError(404, "Usuario de personal no encontrado.");
    }

    internal static async Task RevokeAsync(NpgsqlConnection db, NpgsqlTransaction tx, int id)
    {
        await db.ExecuteAsync("""
            UPDATE auth_sessions SET revoked_at=now() WHERE user_id=@id AND revoked_at IS NULL;
            UPDATE password_resets SET consumed_at=now() WHERE user_id=@id AND consumed_at IS NULL;
            """, new { id }, tx);
    }

    internal async Task WriteContactAsync(NpgsqlConnection db, NpgsqlTransaction tx, int id, string identification, string email)
    {
        await db.ExecuteAsync("""
            UPDATE app_users SET identification_enc=@identificationEnc,identification_idx=@identificationIdx,
              email_enc=@emailEnc,email_idx=@emailIdx WHERE id=@id
            """, new { id, identificationEnc = privacy.Encrypt(identification), identificationIdx = privacy.BlindIndex(identification),
            emailEnc = privacy.Encrypt(email), emailIdx = privacy.BlindIndex(email) }, tx);
    }

    internal async Task<PublicUser> UpdateStaffAsync(int id, EditUserInput input)
    {
        var fields = IdentityRules.Validate(input);
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockStaffAsync(db, tx, id);
        await WriteContactAsync(db, tx, id, fields.Identification, fields.Email);
        var row = await db.QuerySingleAsync<UserRow>($"""
            UPDATE app_users SET username=@Username,role=@Role WHERE id=@id RETURNING {Columns}
            """, new { id, fields.Username, fields.Role }, tx);
        await RevokeAsync(db, tx, id);
        await tx.CommitAsync();
        return View(row);
    }

    internal async Task<PublicUser> ChangeStatusAsync(int id, string? status, bool approve, int actor)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var previous = await LockStaffAsync(db, tx, id);
        if (approve && previous.Status != "PENDING")
            throw new ApiError(409, "Solo se aprueban usuarios pendientes.");
        if (!approve && previous.Status == "PENDING" && status != "DELETED")
            throw new ApiError(409, "Aprueba el usuario pendiente antes de cambiar su estado.");
        if (status is not ("ACTIVE" or "BLOCKED" or "INACTIVE" or "DELETED"))
            throw new ApiError(400, "Estado de usuario inválido.");
        var row = await db.QuerySingleAsync<UserRow>($"""
            UPDATE app_users SET status=@status, approved_by=CASE WHEN @approve THEN @actor ELSE approved_by END,
              approved_at=CASE WHEN @approve THEN now() ELSE approved_at END WHERE id=@id RETURNING {Columns}
            """, new { id, status, approve, actor }, tx);
        await RevokeAsync(db, tx, id);
        await tx.CommitAsync();
        return View(row);
    }
}

public sealed class CustomerIdentity
{
    private readonly UserDirectory directory;
    public CustomerIdentity(NpgsqlDataSource source, Privacy privacy) => directory = new(source, privacy);

    public async Task<int> CreateAsync(NpgsqlConnection db, NpgsqlTransaction tx, string identification, string email, int actorId)
    {
        var username = "cliente0" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
        var fields = IdentityRules.Validate(new(username, "CLIENTE", identification, email), staffOnly: false);
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var row = await directory.InsertAsync(db, tx, fields, secret, "ACTIVE", actorId);
        return row.Id;
    }

    public async Task UpdateAsync(NpgsqlConnection db, NpgsqlTransaction tx, int userId, string identification, string email, bool active)
    {
        var existing = await db.QuerySingleOrDefaultAsync<UserRow>($"""
            SELECT {UserDirectory.Columns} FROM app_users WHERE id=@userId AND role='CLIENTE' FOR UPDATE
            """, new { userId }, tx) ?? throw new ApiError(404, "Cuenta del cliente no encontrada.");
        var fields = IdentityRules.Validate(new(existing.Username, "CLIENTE", identification, email), staffOnly: false);
        var current = directory.View(existing);
        var status = active ? "ACTIVE" : "INACTIVE";
        if (current.Email == fields.Email && current.Identification == fields.Identification && current.Status == status) return;
        await directory.WriteContactAsync(db, tx, userId, fields.Identification, fields.Email);
        await db.ExecuteAsync("UPDATE app_users SET status=@status WHERE id=@userId", new { userId, status }, tx);
        await UserDirectory.RevokeAsync(db, tx, userId);
    }
}
