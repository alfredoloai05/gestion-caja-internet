using System.Security.Cryptography;
using System.Text;

namespace Caja;

internal sealed record LoginAccount(int Id, string Role, string Status, string EncryptedHash, FailedLogins Failures);
internal sealed record RecoveryAddress(int Id, string Username, string Email);

internal interface IAccountStore
{
    Task<T> WithLockedLoginAsync<T>(string username, Func<LoginAccount?, ILoginTransaction, Task<T>> action);
    Task<IdentityProfile?> ActiveProfileAsync(int id);
    Task LogoutAsync(Guid session, int userId);
    Task<RecoveryAddress?> CreateRecoveryAsync(string key, string tokenHash);
    Task<int?> ResetPasswordAsync(string tokenHash, Func<string> passwordHash);
}

internal interface ILoginTransaction
{
    Task<DateTime> NowAsync();
    Task SaveFailuresAsync(int userId, FailedLogins failures);
    Task RevokeSessionsAsync(int userId);
    Task CreateSessionAsync(int userId, Guid session, DateTime expires);
    Task<IdentityProfile> ProfileAsync(int userId);
}

internal interface IAccountSecurity
{
    bool MatchesPassword(string? encryptedHash, string password);
    string HashPassword(string password);
    string Issue(int userId, string role, Guid session, DateTime expires);
}

internal interface IRecoveryMail
{
    Task SendAsync(RecoveryAddress address, string token);
}

internal sealed class AccountAccess(IAccountStore store, IAccountSecurity security, IRecoveryMail mail,
    ILogger<AccountAccess> log)
{
    internal async Task<LoginResult> LoginAsync(LoginInput input)
    {
        var username = input.Username?.Trim() ?? "";
        if (username.Length is 0 or > 20) throw InvalidLogin();
        var password = input.Password;
        var wellFormed = password is { Length: > 0 and <= 30 };

        // El rechazo se devuelve antes de lanzar la excepción para confirmar el contador y la revocación.
        var result = await store.WithLockedLoginAsync<LoginResult?>(username, async (account, transaction) =>
        {
            var now = await transaction.NowAsync();
            var canAttempt = account is { Status: "ACTIVE" } && !account.Failures.IsLocked(now);
            var matches = security.MatchesPassword(canAttempt && wellFormed ? account!.EncryptedHash : null, wellFormed ? password! : "")
                && wellFormed;
            if (!canAttempt) return null;

            var active = account!;
            if (!matches)
            {
                var failures = active.Failures.RecordFailure(now);
                await transaction.SaveFailuresAsync(active.Id, failures);
                if (failures.IsLocked(now)) await transaction.RevokeSessionsAsync(active.Id);
                return null;
            }

            if (active.Failures.Count != 0) await transaction.SaveFailuresAsync(active.Id, default);
            var session = Guid.NewGuid();
            var expires = now.AddHours(1);
            await transaction.CreateSessionAsync(active.Id, session, expires);
            var profile = await transaction.ProfileAsync(active.Id);
            var token = security.Issue(active.Id, active.Role, session, expires);
            return new(token, profile.User, profile.Menu);
        });

        if (result is null)
        {
            log.LogWarning("Inicio de sesión rechazado");
            throw InvalidLogin();
        }
        log.LogInformation("Inicio de sesión aceptado para usuario {ActorId} con rol {ActorRole}", result.User.Id, result.User.Role);
        return result;
    }

    internal async Task<IdentityProfile> MeAsync(int id) =>
        await store.ActiveProfileAsync(id) ?? throw new ApplicationError(ApplicationErrorKind.Unauthorized, "Cuenta sin acceso.");

    internal Task LogoutAsync(Guid session, int actor) => store.LogoutAsync(session, actor);

    internal async Task ForgotAsync(ForgotInput input)
    {
        var key = input.Username?.Trim() ?? "";
        if (key.Length is 0 or > 254)
            throw new ApplicationError(ApplicationErrorKind.Invalid, "Ingresa tu usuario o correo.");
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var address = await store.CreateRecoveryAsync(key, Digest(token));
        if (address is not null) await mail.SendAsync(address, token);
    }

    internal async Task ResetAsync(ResetInput input)
    {
        IdentityRules.Password(input.Password);
        if (input.Token is null || input.Token.Length != 43) throw InvalidToken();
        var id = await store.ResetPasswordAsync(Digest(input.Token), () => security.HashPassword(input.Password))
            ?? throw InvalidToken();
        log.LogInformation("Contraseña restablecida para usuario {ActorId}", id);
    }

    private static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static ApplicationError InvalidLogin() => new(ApplicationErrorKind.Unauthorized, "Usuario o contraseña incorrectos.");
    private static ApplicationError InvalidToken() => new(ApplicationErrorKind.Invalid, "El enlace no es válido o ha caducado.");
}
