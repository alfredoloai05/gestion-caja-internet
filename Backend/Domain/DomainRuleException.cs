namespace Caja;

public enum DomainRuleKind { Invalid, Conflict }

public sealed class DomainRuleException(DomainRuleKind kind, string message) : Exception(message)
{
    public DomainRuleKind Kind { get; } = kind;
}
