using System.Globalization;
using System.Security.Claims;
using Npgsql;

namespace Caja;

public sealed class ApiError(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public static class ActorClaims
{
    public static int ActorId(this ClaimsPrincipal actor) =>
        int.TryParse(actor.FindFirstValue("sub"), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
        ? id : throw new ApiError(401, "Inicia sesión de nuevo.");

    public static string Role(this ClaimsPrincipal actor) =>
        actor.FindFirstValue("role") ?? throw new ApiError(401, "La sesión no tiene rol.");
}

public sealed class ApiErrors(RequestDelegate next, ILogger<ApiErrors> logger)
{
    private static int ApplicationStatus(ApplicationErrorKind kind) => kind switch
    {
        ApplicationErrorKind.Invalid => 400,
        ApplicationErrorKind.Unauthorized => 401,
        ApplicationErrorKind.Forbidden => 403,
        ApplicationErrorKind.NotFound => 404,
        ApplicationErrorKind.Conflict => 409,
        _ => 500
    };

    public async Task InvokeAsync(HttpContext context)
    {
        try { await next(context); }
        catch (Exception error) when (!context.Response.HasStarted)
        {
            var (status, message) = error switch {
                DomainRuleException rule => (rule.Kind == DomainRuleKind.Conflict ? 409 : 400, rule.Message),
                ApplicationError expected => (ApplicationStatus(expected.Kind), expected.Message),
                ApiError expected => (expected.StatusCode, expected.Message),
                BadHttpRequestException bad => (bad.StatusCode, "Revisa el formato de los datos enviados."),
                PostgresException { SqlState: "P0001" } => (409, "Se agotó la numeración diaria de este tipo de atención."),
                PostgresException { SqlState: "23505" } => (409, "El registro ya existe."),
                PostgresException { SqlState: "23503" or "23514" } => (409, "Los datos no cumplen la relación o el estado requerido."),
                PostgresException { SqlState: "40001" or "40P01" } => (409, "Otro usuario modificó el registro. Actualiza los datos y repite la operación."),
                _ => (500, "No se pudo completar la solicitud.")
            };
            if (status >= 500)
                logger.LogError("Error {ErrorType} en {Route} con referencia {TraceId}",
                    error.GetType().Name, context.GetEndpoint()?.DisplayName, context.TraceIdentifier);
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(new { message, traceId = context.TraceIdentifier });
        }
    }
}

public sealed class ApiAudit(RequestDelegate next, ILogger<ApiAudit> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);
        var status = context.Response.StatusCode;
        var method = context.Request.Method;
        if (status < 400 && HttpMethods.IsGet(method)) return;
        var actor = context.User.FindFirstValue("sub") ?? "anónimo";
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "(sin ruta)";
        var id = context.Request.RouteValues.GetValueOrDefault("id")?.ToString();
        logger.Log(status >= 500 ? LogLevel.Error : status >= 400 ? LogLevel.Warning : LogLevel.Information,
            "Operación {Method} {Route} sobre {ResourceId} por {ActorId} con HTTP {Status} ref {TraceId}",
            method, route, id, actor, status, context.TraceIdentifier);
    }
}
