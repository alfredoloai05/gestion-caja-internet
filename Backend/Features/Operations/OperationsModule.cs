using System.Security.Claims;

namespace Caja;

public static class Operations
{
    internal sealed record BoxInput(string? Name);
    internal sealed record CashierAssignment(int[]? CashierIds);

    public static IServiceCollection AddOperations(this IServiceCollection services) => services
        .AddScoped<IOperationsStore, PgOperationsStore>()
        .AddScoped<IIndicatorQueries, PgIndicatorQueries>()
        .AddScoped<OperationsService>()
        .AddScoped<IndicatorService>();

    public static void MapOperations(this WebApplication app)
    {
        var boxes = app.MapGroup("/api/boxes").WithTags("Cajas");
        const string assignment = "/assignments";
        const string cash = "/cash";
        boxes.MapGet("", (ClaimsPrincipal user, OperationsService operations) => operations.ListBoxes(Actor(user)))
            .RequireAuthorization(p => p.RequireRole("ADMIN", "GESTOR", "CAJERO")).RequireMenu(assignment, cash, "/clients");
        boxes.MapGet("/{id:int}", (int id, ClaimsPrincipal user, OperationsService operations) => operations.GetBox(id, Actor(user)))
            .RequireAuthorization(p => p.RequireRole("ADMIN", "GESTOR", "CAJERO")).RequireMenu(assignment, cash, "/clients");
        boxes.MapPost("", async (BoxInput input, OperationsService operations) =>
        {
            var id = await operations.CreateBox(input.Name);
            return Results.Created($"/api/boxes/{id}", new { id });
        }).RequireAuthorization(p => p.RequireRole("ADMIN")).RequireMenu(assignment);
        boxes.MapPut("/{id:int}", (int id, BoxInput input, OperationsService operations) =>
            NoContent(operations.RenameBox(id, input.Name))).RequireAuthorization(p => p.RequireRole("ADMIN")).RequireMenu(assignment);
        boxes.MapDelete("/{id:int}", (int id, OperationsService operations) =>
            NoContent(operations.DeleteBox(id))).RequireAuthorization(p => p.RequireRole("ADMIN")).RequireMenu(assignment);
        boxes.MapPut("/{id:int}/cashiers", (int id, CashierAssignment input, OperationsService operations) =>
            NoContent(operations.AssignCashiers(id, input.CashierIds))).RequireAuthorization(p => p.RequireRole("GESTOR")).RequireMenu(assignment);
        boxes.MapPost("/{id:int}/open", (int id, ClaimsPrincipal user, OperationsService operations) =>
            NoContent(operations.OpenBox(id, Actor(user)))).RequireAuthorization(p => p.RequireRole("CAJERO")).RequireMenu(cash);
        boxes.MapPost("/{id:int}/close", (int id, ClaimsPrincipal user, OperationsService operations) =>
            NoContent(operations.CloseBox(id, Actor(user)))).RequireAuthorization(p => p.RequireRole("CAJERO")).RequireMenu(cash);

        var tickets = app.MapGroup("/api/tickets").WithTags("Turnos");
        tickets.MapGet("", (ClaimsPrincipal user, OperationsService operations) => operations.ListTickets(Actor(user)))
            .RequireAuthorization(p => p.RequireRole("ADMIN", "GESTOR", "CAJERO")).RequireMenu(assignment, cash);
        tickets.MapGet("/{id:int}", (int id, ClaimsPrincipal user, OperationsService operations) => operations.GetTicket(id, Actor(user)))
            .RequireAuthorization(p => p.RequireRole("ADMIN", "GESTOR", "CAJERO")).RequireMenu(assignment, cash);
        tickets.MapPost("", async (TicketInput input, ClaimsPrincipal user, OperationsService operations) =>
        {
            var id = await operations.CreateTicket(input, user.ActorId());
            return Results.Created($"/api/tickets/{id}", new { id });
        }).RequireAuthorization(p => p.RequireRole("GESTOR")).RequireMenu(assignment);
        tickets.MapPut("/{id:int}", (int id, TicketInput input, ClaimsPrincipal user, OperationsService operations) =>
            NoContent(operations.EditTicket(id, input, user.ActorId()))).RequireAuthorization(p => p.RequireRole("GESTOR")).RequireMenu(assignment);
        tickets.MapDelete("/{id:int}", (int id, ClaimsPrincipal user, OperationsService operations) =>
            NoContent(operations.CancelTicket(id, user.ActorId()))).RequireAuthorization(p => p.RequireRole("GESTOR")).RequireMenu(assignment);
        tickets.MapPost("/{id:int}/start", (int id, ClaimsPrincipal user, OperationsService operations) =>
            NoContent(operations.StartTicket(id, Actor(user)))).RequireAuthorization(p => p.RequireRole("CAJERO")).RequireMenu(cash);

        app.MapGet("/api/welcome", (ClaimsPrincipal user, IndicatorService indicators) => indicators.Welcome(user.Role(), user.ActorId()))
            .WithTags("Indicadores").RequireAuthorization().RequireMenu("/welcome");
        app.MapGet("/api/dashboard", (string? from, string? to, IndicatorService indicators) => indicators.Dashboard(from, to))
            .WithTags("Indicadores").RequireAuthorization(p => p.RequireRole("ADMIN")).RequireMenu("/dashboard");
    }

    public static Guid SessionId(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue("sid"), out var id)
            ? id : throw new ApiError(401, "La sesión no es válida.");

    private static OperationsActor Actor(ClaimsPrincipal user) => new(user.ActorId(), user.Role(), SessionId(user));

    private static async Task<IResult> NoContent(Task action)
    {
        await action;
        return Results.NoContent();
    }
}
