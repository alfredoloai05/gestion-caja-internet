using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using Microsoft.AspNetCore.WebUtilities;
using Npgsql;

namespace Caja;

internal sealed class AccountAccess(NpgsqlDataSource source, Privacy privacy, UserDirectory directory,
    IConfiguration config, ILogger<AccountAccess> log)
{
    internal async Task<object> LoginAsync(LoginInput input)
    {
        var name = input.Username?.Trim() ?? "";
        if (name.Length is 0 or > 20 || string.IsNullOrEmpty(input.Password) || input.Password.Length > 30)
            throw new ApiError(401, "Usuario o contraseña incorrectos.");
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var row = await db.QuerySingleOrDefaultAsync<UserRow>($"""
            SELECT {UserDirectory.Columns}, password_hash_enc AS PasswordHashEnc
            FROM app_users WHERE lower(username)=lower(@name) FOR UPDATE
            """, new { name }, tx);
        if (row is null || row.Status != "ACTIVE" || !privacy.MatchesPassword(row.PasswordHashEnc, input.Password))
        {
            log.LogWarning("Inicio de sesión rechazado");
            throw new ApiError(401, "Usuario o contraseña incorrectos o cuenta sin acceso.");
        }
        var session = Guid.NewGuid();
        var expires = DateTime.UtcNow.AddHours(1);
        await db.ExecuteAsync("INSERT INTO auth_sessions(id,user_id,expires_at) VALUES (@session,@id,@expires)",
            new { session, row.Id, expires }, tx);
        var menu = await MenuAsync(db, row.Role, tx);
        var token = privacy.Issue(row.Id, row.Role, session, expires);
        await tx.CommitAsync();
        log.LogInformation("Inicio de sesión aceptado para usuario {ActorId} con rol {ActorRole}", row.Id, row.Role);
        return new { token, user = directory.View(row), menu };
    }

    private static Task<IEnumerable<MenuEntry>> MenuAsync(NpgsqlConnection db, string role, NpgsqlTransaction? tx = null) =>
        db.QueryAsync<MenuEntry>("SELECT label,path FROM role_menu WHERE role=@role ORDER BY position", new { role }, tx);

    internal async Task<object> MeAsync(int id)
    {
        await using var db = await source.OpenConnectionAsync();
        var row = await db.QuerySingleOrDefaultAsync<UserRow>($"SELECT {UserDirectory.Columns} FROM app_users WHERE id=@id AND status='ACTIVE'", new { id })
            ?? throw new ApiError(401, "Cuenta sin acceso.");
        return new { user = directory.View(row), menu = await MenuAsync(db, row.Role) };
    }

    internal async Task LogoutAsync(Guid sid, int actor)
    {
        await using var db = await source.OpenConnectionAsync();
        await db.ExecuteAsync("UPDATE auth_sessions SET revoked_at=now() WHERE id=@sid AND user_id=@actor AND revoked_at IS NULL", new { sid, actor });
    }

    private static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    internal async Task ForgotAsync(ForgotInput input)
    {
        var key = input.Username?.Trim() ?? "";
        if (key.Length is 0 or > 254) throw new ApiError(400, "Ingresa tu usuario o correo.");
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var row = await db.QuerySingleOrDefaultAsync<UserRow>($"""
            SELECT {UserDirectory.Columns} FROM app_users WHERE status='ACTIVE'
              AND (lower(username)=lower(@key) OR email_idx=@emailIdx) FOR UPDATE
            """, new { key, emailIdx = privacy.BlindIndex(key) }, tx);
        if (row is null) return;
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        await db.ExecuteAsync("""
            UPDATE password_resets SET consumed_at=now() WHERE user_id=@id AND consumed_at IS NULL;
            INSERT INTO password_resets(token_hash,user_id,expires_at) VALUES (@hash,@id,now()+interval '20 minutes');
            """, new { row.Id, hash = Digest(token) }, tx);
        await tx.CommitAsync();
        try
        {
            var publicUrl = config["Smtp:PublicUrl"] ?? "http://localhost:4200";
            var link = publicUrl.TrimEnd('/') + "/reset-password?token=" + Uri.EscapeDataString(token);
            using var message = new MailMessage(
                config["Smtp:From"] ?? "cuentas@caja.test", privacy.Decrypt(row.EmailEnc),
                "Acceso a tu cuenta de Caja",
                $"Tu nombre de usuario es {row.Username}.\n\nAbre este enlace para definir tu contraseña. Caduca en 20 minutos y solo se utiliza una vez.\n\n{link}\n\nSi no solicitaste este cambio, puedes ignorar el mensaje.");
            using var smtp = new SmtpClient(config["Smtp:Host"] ?? "localhost", config.GetValue("Smtp:Port", 1025));
            smtp.EnableSsl = config.GetValue("Smtp:EnableSsl", false);
            if (!string.IsNullOrEmpty(config["Smtp:Username"]))
                smtp.Credentials = new NetworkCredential(config["Smtp:Username"], config["Smtp:Password"]);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await smtp.SendMailAsync(message, timeout.Token);
        }
        catch (Exception ex) when (ex is SmtpException or OperationCanceledException or InvalidOperationException)
        {
            log.LogError("Falló la entrega de recuperación para usuario {ActorId} ({ErrorKind})", row.Id, ex.GetType().Name);
        }
    }

    internal async Task ResetAsync(ResetInput input)
    {
        IdentityRules.Password(input.Password);
        if (input.Token is null || input.Token.Length != 43) throw InvalidToken();
        var hash = Digest(input.Token);
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var id = await db.QuerySingleOrDefaultAsync<int?>("""
            SELECT u.id FROM app_users u JOIN password_resets r ON r.user_id=u.id
            WHERE r.token_hash=@hash AND r.consumed_at IS NULL AND r.expires_at>now() AND u.status='ACTIVE'
            FOR UPDATE OF u
            """, new { hash }, tx) ?? throw InvalidToken();
        var consumed = await db.ExecuteAsync("""
            UPDATE password_resets SET consumed_at=now()
            WHERE token_hash=@hash AND consumed_at IS NULL AND expires_at>now()
            """, new { hash }, tx);
        if (consumed != 1) throw InvalidToken();
        await db.ExecuteAsync("UPDATE app_users SET password_hash_enc=@password WHERE id=@id",
            new { id, password = privacy.HashPassword(input.Password) }, tx);
        await UserDirectory.RevokeAsync(db, tx, id);
        await tx.CommitAsync();
        log.LogInformation("Contraseña restablecida para usuario {ActorId}", id);
    }

    private static ApiError InvalidToken() => new(400, "El enlace no es válido o ha caducado.");
}
