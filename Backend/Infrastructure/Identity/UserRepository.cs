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
    public int? CreatedBy { get; set; }
}

internal sealed class UserRepository(NpgsqlDataSource source, Privacy privacy) : IUserDirectoryStore
{
    internal const string Columns = """
        id, username, role, status, identification_enc AS IdentificationEnc, email_enc AS EmailEnc,
        created_by AS CreatedBy
        """;

    internal PublicUser View(UserRow row) => new(row.Id, row.Username, row.Role, row.Status,
        privacy.Decrypt(row.IdentificationEnc), privacy.Decrypt(row.EmailEnc), row.CreatedBy);

    public async Task<IEnumerable<PublicUser>> ListAsync(int actor, bool admin, int? id = null)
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

    internal Task<UserRow> InsertAsync(NpgsqlConnection db, NpgsqlTransaction tx, IdentityFields fields,
        string password, string status, int? creator) =>
        db.QuerySingleAsync<UserRow>($"""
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

    public async Task<IReadOnlyList<PublicUser>> CreateStaffAsync(IEnumerable<NewStaff> inputs, int creator, bool admin)
    {
        var result = new List<PublicUser>();
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        foreach (var input in inputs)
        {
            try
            {
                var row = await InsertAsync(db, tx, input.Fields, input.Password, admin ? "ACTIVE" : "PENDING", creator);
                result.Add(View(row));
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw new ApplicationError(ApplicationErrorKind.Conflict,
                    $"Registro {result.Count + 1}: nombre de usuario, identificación o correo ya registrado.");
            }
        }
        await tx.CommitAsync();
        return result;
    }

    private static async Task<UserRow> LockStaffAsync(NpgsqlConnection db, NpgsqlTransaction tx, int id) =>
        await db.QuerySingleOrDefaultAsync<UserRow>($"""
            SELECT {Columns} FROM app_users WHERE id=@id AND role IN ('GESTOR','CAJERO') AND status<>'DELETED' FOR UPDATE
            """, new { id }, tx) ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Usuario de personal no encontrado.");

    internal static Task RevokeSessionsAsync(NpgsqlConnection db, NpgsqlTransaction tx, int userId) =>
        db.ExecuteAsync("UPDATE auth_sessions SET revoked_at=now() WHERE user_id=@userId AND revoked_at IS NULL", new { userId }, tx);

    internal static async Task RevokeAccessAsync(NpgsqlConnection db, NpgsqlTransaction tx, int userId)
    {
        await RevokeSessionsAsync(db, tx, userId);
        await db.ExecuteAsync("UPDATE password_resets SET consumed_at=now() WHERE user_id=@userId AND consumed_at IS NULL", new { userId }, tx);
    }

    internal Task WriteContactAsync(NpgsqlConnection db, NpgsqlTransaction tx, int id, string identification, string email) =>
        db.ExecuteAsync("""
            UPDATE app_users SET identification_enc=@identificationEnc,identification_idx=@identificationIdx,
              email_enc=@emailEnc,email_idx=@emailIdx WHERE id=@id
            """, new { id, identificationEnc = privacy.Encrypt(identification), identificationIdx = privacy.BlindIndex(identification),
            emailEnc = privacy.Encrypt(email), emailIdx = privacy.BlindIndex(email) }, tx);

    public async Task<PublicUser> UpdateStaffAsync(int id, IdentityFields fields)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockStaffAsync(db, tx, id);
        await WriteContactAsync(db, tx, id, fields.Identification, fields.Email);
        var row = await db.QuerySingleAsync<UserRow>($"""
            UPDATE app_users SET username=@Username,role=@Role WHERE id=@id RETURNING {Columns}
            """, new { id, fields.Username, fields.Role }, tx);
        await RevokeAccessAsync(db, tx, id);
        await tx.CommitAsync();
        return View(row);
    }

    public async Task<PublicUser> ChangeStatusAsync(int id, string status, bool approve, int actor, Action<string> validateStatus)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var previous = await LockStaffAsync(db, tx, id);
        validateStatus(previous.Status);
        var row = await db.QuerySingleAsync<UserRow>($"""
            UPDATE app_users SET status=@status, approved_by=CASE WHEN @approve THEN @actor ELSE approved_by END,
              approved_at=CASE WHEN @approve THEN now() ELSE approved_at END WHERE id=@id RETURNING {Columns}
            """, new { id, status, approve, actor }, tx);
        await RevokeAccessAsync(db, tx, id);
        await tx.CommitAsync();
        return View(row);
    }

    internal async Task SeedAdminAsync(IConfiguration configuration)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await db.ExecuteAsync("SELECT pg_advisory_xact_lock(731920641)", transaction: tx);
        if (!await db.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM app_users WHERE role='ADMIN')", transaction: tx))
        {
            string Read(string key) => configuration["Bootstrap:" + key]
                ?? throw new InvalidOperationException($"Falta Bootstrap__{key} para la creación inicial.");
            var fields = IdentityRules.Validate(new(Read("Username"), "ADMIN", Read("Identification"), Read("Email")), staffOnly: false);
            var password = Read("Password");
            IdentityRules.Password(password);
            await InsertAsync(db, tx, fields, password, "ACTIVE", null);
        }
        await tx.CommitAsync();
    }
}
