namespace Caja;

public static class BoxRules
{
    public static string Name(string? raw)
    {
        var name = raw?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 80)
            throw new DomainRuleException(DomainRuleKind.Invalid, "El nombre de la caja debe tener entre 1 y 80 caracteres.");
        return name;
    }

    public static int[] Assignment(int[]? cashierIds)
    {
        if (cashierIds is null || cashierIds.Length > 2 || cashierIds.Distinct().Count() != cashierIds.Length)
            throw new DomainRuleException(DomainRuleKind.Invalid, "Asigna hasta dos cajeros distintos por caja.");
        return cashierIds;
    }
}
