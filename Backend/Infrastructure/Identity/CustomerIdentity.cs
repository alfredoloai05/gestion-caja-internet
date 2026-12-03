using System.Security.Cryptography;
using Dapper;
using Npgsql;

namespace Caja;

public sealed class CustomerIdentity(NpgsqlDataSource source, Privacy privacy)
{
    private readonly UserRepository users = new(source, privacy);

    public async Task<int> CreateAsync(NpgsqlConnection db, NpgsqlTransaction tx, string identification, string email, int actorId)
    {
        var username = "cliente0" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
        var fields = IdentityRules.Validate(new(username, "CLIENTE", identification, email), staffOnly: false);
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var row = await users.InsertAsync(db, tx, fields, secret, "ACTIVE", actorId);
        return row.Id;
    }

    public async Task UpdateAsync(NpgsqlConnection db, NpgsqlTransaction tx, int userId, string identification, string email, bool active)
    {
        var existing = await db.QuerySingleOrDefaultAsync<UserRow>($"""
            SELECT {UserRepository.Columns} FROM app_users WHERE id=@userId AND role='CLIENTE' FOR UPDATE
            """, new { userId }, tx) ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Cuenta del cliente no encontrada.");
        var fields = IdentityRules.Validate(new(existing.Username, "CLIENTE", identification, email), staffOnly: false);
        var current = users.View(existing);
        var status = active ? "ACTIVE" : "INACTIVE";
        if (current.Email == fields.Email && current.Identification == fields.Identification && current.Status == status) return;
        await users.WriteContactAsync(db, tx, userId, fields.Identification, fields.Email);
        await db.ExecuteAsync("UPDATE app_users SET status=@status WHERE id=@userId", new { userId, status }, tx);
        await UserRepository.RevokeAccessAsync(db, tx, userId);
    }
}
