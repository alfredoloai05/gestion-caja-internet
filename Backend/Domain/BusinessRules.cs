using System.Net.Mail;
using System.Text.RegularExpressions;

namespace Caja;

public sealed record ClientInput(string? FirstName, string? LastName, string? Identification,
    string? Email, string? Phone, string? Address, string? AddressReference, bool? Active = null);

public sealed record ServiceInput(string? Name, string? Description, string? Equipment, int SpeedMbps, decimal Price);
public sealed record PaymentMethodInput(string? Name);
public sealed record NewContract(int TurnId, int ClientId, int ServiceId, int PaymentMethodId, DateOnly EndDate);
public sealed record Replacement(int TurnId, int ServiceId);
public sealed record ChangePaymentMethod(int TurnId, int PaymentMethodId);
public sealed record NewPayment(int TurnId, decimal Amount);

internal static class BusinessRules
{
    public static readonly TimeZoneInfo Ecuador = TimeZoneInfo.FindSystemTimeZoneById(TicketRules.BusinessTimeZone);
    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Ecuador).DateTime);

    public static ClientInput Normalize(ClientInput input)
    {
        var email = input.Email?.Trim() ?? "";
        if (email.Length > 254 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
            throw new DomainRuleException(DomainRuleKind.Invalid, "Ingresa un correo válido.");

        var phone = input.Phone?.Trim() ?? "";
        if (!Regex.IsMatch(phone, @"\A09[0-9]{8,}\z"))
            throw new DomainRuleException(DomainRuleKind.Invalid, "El teléfono debe empezar con 09 y tener al menos 10 dígitos.");

        return input with
        {
            FirstName = Text(input.FirstName, "Los nombres", 1, 100),
            LastName = Text(input.LastName, "Los apellidos", 1, 100),
            Identification = Document(input.Identification),
            Email = email,
            Phone = phone,
            Address = Text(input.Address, "La dirección", 20, 100),
            AddressReference = Text(input.AddressReference, "La referencia", 20, 100)
        };
    }

    public static string Document(string? value)
    {
        var document = value?.Trim() ?? "";
        if (!Regex.IsMatch(document, @"\A[0-9]{10,13}\z"))
            throw new DomainRuleException(DomainRuleKind.Invalid, "La identificación debe contener entre 10 y 13 dígitos.");
        return document;
    }

    public static string Text(string? value, string label, int min, int max)
    {
        var text = value?.Trim() ?? "";
        if (text.Length < min || text.Length > max)
            throw new DomainRuleException(DomainRuleKind.Invalid, $"{label} debe tener entre {min} y {max} caracteres.");
        return text;
    }

    public static void Money(decimal value)
    {
        if (value <= 0 || value > 9999999999.99m || decimal.Round(value, 2) != value)
            throw new DomainRuleException(DomainRuleKind.Invalid, "El valor debe ser positivo y tener como máximo dos decimales.");
    }

    public static ServiceInput Normalize(ServiceInput item)
    {
        if (item.SpeedMbps <= 0)
            throw new DomainRuleException(DomainRuleKind.Invalid, "La velocidad debe ser mayor que cero.");
        Money(item.Price);
        return item with
        {
            Name = Text(item.Name, "El nombre", 1, 100),
            Description = Text(item.Description, "La descripción", 1, 300),
            Equipment = Text(item.Equipment, "Los equipos", 1, 300)
        };
    }
}
