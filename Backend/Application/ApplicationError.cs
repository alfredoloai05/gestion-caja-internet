namespace Caja;

public enum ApplicationErrorKind { Invalid, Unauthorized, Forbidden, NotFound, Conflict }

public sealed class ApplicationError(ApplicationErrorKind kind, string message) : Exception(message)
{
    public ApplicationErrorKind Kind { get; } = kind;
}
