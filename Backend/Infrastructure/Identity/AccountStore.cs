using Dapper;
using Npgsql;

namespace Caja;

internal sealed class AccountStore(NpgsqlDataSource source, Privacy privacy, UserRepository users) : IAccountStore
{
    private sealed class LoginRow
    {
        public int Id { get; set; }
        public string Role { get; set; } = "";
        public string Status { get; set; } = "";
        public string PasswordHashEnc { get; set; } = "";
        public int FailedLoginCount { get; set; }
        public DateTime? LoginLockedUntil { get; set; }
    }

    public async Task<T> WithLockedLoginAsync<T>(string username, Func<LoginAccount?, ILoginTransaction, Task<T>> action)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var row = await db.QuerySingleOrDefaultAsync<LoginRow>("""
            SELECT id, role, status, password_hash_enc, failed_login_count, login_locked_until
            FROM app_users WHERE lower(username)=lower(@username) FOR UPDATE
            """, new { username }, tx);
        LoginAccount? account = row is null ? null : new(row.Id, row.Role, row.Status, row.PasswordHashEnc,
            new(row.FailedLoginCount, row.LoginLockedUntil));
        var result = await action(account, new LoginTransaction(db, tx, users));
        await tx.CommitAsync();
        return result;
    }

    public async Task<IdentityProfile?> ActiveProfileAsync(int id)
    {
        await using var db = await source.OpenConnectionAsync();
        return await ReadProfileAsync(db, null, users, id);
    }

    private static async Task<IdentityProfile?> ReadProfileAsync(NpgsqlConnection db, NpgsqlTransaction? tx, UserRepository users, int id)
    {
        var row = await db.QuerySingleOrDefaultAsync<UserRow>($"""
            SELECT {UserRepository.Columns} FROM app_users WHERE id=@id AND status='ACTIVE'
            """, new { id }, tx);
        if (row is null) return null;
        var menu = await RoleMenuRepository.VisibleAsync(db, row.Role, tx);
        return new(users.View(row), menu);
    }

    public async Task LogoutAsync(Guid session, int userId)
    {
        await using var db = await source.OpenConnectionAsync();
        await db.ExecuteAsync("""
            UPDATE auth_sessions SET revoked_at=now() WHERE id=@session AND user_id=@userId AND revoked_at IS NULL
            """, new { session, userId });
    }

    internal async Task<bool> IsValidSessionAsync(Guid session, int userId, string? role, CancellationToken cancellationToken)
    {
        await using var db = await source.OpenConnectionAsync(cancellationToken);
        return await db.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS(SELECT 1 FROM auth_sessions s JOIN app_users u ON u.id=s.user_id
              WHERE s.id=@session AND u.id=@userId AND u.role=@role AND u.status='ACTIVE'
                AND s.revoked_at IS NULL AND s.expires_at>now())
            """, new { session, userId, role }, cancellationToken: cancellationToken));
    }

    public async Task<RecoveryAddress?> CreateRecoveryAsync(string key, string tokenHash)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var row = await db.QuerySingleOrDefaultAsync<UserRow>("""
            SELECT id, username, email_enc FROM app_users WHERE status='ACTIVE'
              AND (lower(username)=lower(@key) OR email_idx=@emailIdx) FOR UPDATE
            """, new { key, emailIdx = privacy.BlindIndex(key) }, tx);
        if (row is null) return null;
        await db.ExecuteAsync("""
            UPDATE password_resets SET consumed_at=now() WHERE user_id=@id AND consumed_at IS NULL;
            INSERT INTO password_resets(token_hash,user_id,expires_at) VALUES (@tokenHash,@id,now()+interval '20 minutes');
            """, new { row.Id, tokenHash }, tx);
        await tx.CommitAsync();
        return new(row.Id, row.Username, privacy.Decrypt(row.EmailEnc));
    }

    public async Task<int?> ResetPasswordAsync(string tokenHash, Func<string> passwordHash)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var id = await db.QuerySingleOrDefaultAsync<int?>("""
            SELECT u.id FROM app_users u JOIN password_resets r ON r.user_id=u.id
            WHERE r.token_hash=@tokenHash AND r.consumed_at IS NULL AND r.expires_at>clock_timestamp() AND u.status='ACTIVE'
            FOR UPDATE OF u
            """, new { tokenHash }, tx);
        if (id is not int userId) return null;
        var consumed = await db.ExecuteAsync("""
            UPDATE password_resets SET consumed_at=now()
            WHERE token_hash=@tokenHash AND consumed_at IS NULL AND expires_at>clock_timestamp()
            """, new { tokenHash }, tx);
        if (consumed != 1) return null;

        await db.ExecuteAsync("""
            UPDATE app_users SET password_hash_enc=@password, failed_login_count=0, login_locked_until=NULL WHERE id=@userId
            """, new { userId, password = passwordHash() }, tx);
        await UserRepository.RevokeAccessAsync(db, tx, userId);
        await tx.CommitAsync();
        return userId;
    }

    private sealed class LoginTransaction(NpgsqlConnection db, NpgsqlTransaction tx, UserRepository users) : ILoginTransaction
    {
        public Task<DateTime> NowAsync() => db.ExecuteScalarAsync<DateTime>("SELECT clock_timestamp()", transaction: tx);

        public Task SaveFailuresAsync(int userId, FailedLogins failures) =>
            db.ExecuteAsync("""
                UPDATE app_users SET failed_login_count=@count, login_locked_until=@lockedUntil WHERE id=@userId
                """, new { userId, failures.Count, failures.LockedUntil }, tx);

        public Task RevokeSessionsAsync(int userId) => UserRepository.RevokeSessionsAsync(db, tx, userId);

        public Task CreateSessionAsync(int userId, Guid session, DateTime expires) =>
            db.ExecuteAsync("""
                INSERT INTO auth_sessions(id,user_id,expires_at) VALUES (@session,@userId,@expires)
                """, new { session, userId, expires }, tx);

        public async Task<IdentityProfile> ProfileAsync(int userId) =>
            await ReadProfileAsync(db, tx, users, userId) ?? throw new InvalidOperationException("No se pudo leer el perfil de la sesión.");
    }
}
