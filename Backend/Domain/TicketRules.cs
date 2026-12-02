namespace Caja;

public static class TicketRules
{
    public const string Pending = "PENDIENTE";
    public const string InProgress = "EN_ATENCION";
    public const string BusinessTimeZone = "America/Guayaquil";

    public static string RequireType(string? type)
    {
        if (type is "AC" or "PS" or "CS" or "FP" or "CC") return type;
        throw new DomainRuleException(DomainRuleKind.Invalid, "Selecciona un tipo válido de atención.");
    }

    public static void RequirePending(string status)
    {
        if (status != Pending)
            throw new DomainRuleException(DomainRuleKind.Conflict, "Solo puedes modificar o iniciar un turno pendiente.");
    }

    public static void RequireProcess(string status, string actualType, string requestedType)
    {
        if (status != InProgress)
            throw new DomainRuleException(DomainRuleKind.Conflict, "Inicia la atención del turno antes de registrar la operación.");
        if (actualType != requestedType)
            throw new DomainRuleException(DomainRuleKind.Conflict, "El tipo de turno no corresponde a la operación.");
    }
}
