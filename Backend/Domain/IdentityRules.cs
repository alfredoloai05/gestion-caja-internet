using System.Net.Mail;
using System.Text.RegularExpressions;

namespace Caja;

internal sealed record IdentityFields(string Username, string Role, string Identification, string Email);

internal static partial class IdentityRules
{
    [GeneratedRegex(@"^(?=.*[A-Za-z])(?=.*[0-9])[A-Za-z0-9]{8,20}\z", RegexOptions.CultureInvariant)]
    private static partial Regex UsernamePattern();

    [GeneratedRegex(@"^[0-9]{10,13}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    internal static IdentityFields Validate(IdentityFields value, bool staffOnly = true)
    {
        var name = value.Username?.Trim() ?? "";
        var identification = value.Identification?.Trim() ?? "";
        var email = value.Email?.Trim() ?? "";
        var role = value.Role?.Trim().ToUpperInvariant() ?? "";
        if (!UsernamePattern().IsMatch(name))
            throw new DomainRuleException(DomainRuleKind.Invalid, "El usuario debe tener de 8 a 20 letras y números, con al menos uno de cada uno.");
        if (!IdPattern().IsMatch(identification))
            throw new DomainRuleException(DomainRuleKind.Invalid, "La identificación debe tener de 10 a 13 dígitos.");
        if (email.Length > 254 || !MailAddress.TryCreate(email, out var mail) || mail.Address != email)
            throw new DomainRuleException(DomainRuleKind.Invalid, "Ingresa un correo válido.");
        if (staffOnly && role is not ("GESTOR" or "CAJERO"))
            throw new DomainRuleException(DomainRuleKind.Invalid, "El rol debe ser GESTOR o CAJERO.");
        return new(name, role, identification, email);
    }

    internal static void Password(string? password)
    {
        if (password is null || password.Length is < 8 or > 30 || !password.Any(char.IsUpper) || !password.Any(char.IsAsciiDigit))
            throw new DomainRuleException(DomainRuleKind.Invalid, "La contraseña debe tener de 8 a 30 caracteres, al menos una mayúscula y un número.");
    }

    internal static void ChangeStaffStatus(string previous, string target, bool approve)
    {
        if (approve && previous != "PENDING")
            throw new DomainRuleException(DomainRuleKind.Conflict, "Solo se aprueban usuarios pendientes.");
        if (!approve && previous == "PENDING" && target != "DELETED")
            throw new DomainRuleException(DomainRuleKind.Conflict, "Aprueba el usuario pendiente antes de cambiar su estado.");
        if (target is not ("ACTIVE" or "BLOCKED" or "INACTIVE" or "DELETED"))
            throw new DomainRuleException(DomainRuleKind.Invalid, "Estado de usuario inválido.");
    }
}
