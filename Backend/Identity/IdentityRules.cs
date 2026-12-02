using System.Net.Mail;
using System.Text.RegularExpressions;

namespace Caja;

public sealed record LoginInput(string Username, string Password);
public sealed record ForgotInput(string Username);
public sealed record ResetInput(string Token, string Password);
public sealed record CreateUserInput(string Username, string Password, string Role, string Identification, string Email);
public sealed record EditUserInput(string Username, string Role, string Identification, string Email);
public sealed record StatusInput(string Status);
public sealed record PublicUser(int Id, string Username, string Role, string Status, string Identification, string Email, int? CreatedBy);
public sealed record MenuEntry(string Label, string Path);

internal static partial class IdentityRules
{
    [GeneratedRegex(@"^(?=.*[A-Za-z])(?=.*[0-9])[A-Za-z0-9]{8,20}\z", RegexOptions.CultureInvariant)]
    private static partial Regex UsernamePattern();
    [GeneratedRegex(@"^[0-9]{10,13}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    internal static EditUserInput Validate(EditUserInput value, bool staffOnly = true)
    {
        var name = value.Username?.Trim() ?? "";
        var identification = value.Identification?.Trim() ?? "";
        var email = value.Email?.Trim() ?? "";
        var role = value.Role?.Trim().ToUpperInvariant() ?? "";
        if (!UsernamePattern().IsMatch(name))
            throw new ApiError(400, "El usuario debe tener de 8 a 20 letras y números, con al menos uno de cada uno.");
        if (!IdPattern().IsMatch(identification))
            throw new ApiError(400, "La identificación debe tener de 10 a 13 dígitos.");
        if (email.Length > 254 || !MailAddress.TryCreate(email, out var mail) || mail.Address != email)
            throw new ApiError(400, "Ingresa un correo válido.");
        if (staffOnly && role is not ("GESTOR" or "CAJERO"))
            throw new ApiError(400, "El rol debe ser GESTOR o CAJERO.");
        return new EditUserInput(name, role, identification, email);
    }

    internal static void Password(string? password)
    {
        if (password is null || password.Length is < 8 or > 30 || !password.Any(char.IsUpper) || !password.Any(char.IsAsciiDigit))
            throw new ApiError(400, "La contraseña debe tener de 8 a 30 caracteres, al menos una mayúscula y un número.");
    }
}
