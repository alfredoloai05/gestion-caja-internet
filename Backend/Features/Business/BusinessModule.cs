using System.Security.Claims;

namespace Caja;

public static class BusinessModule
{
    public sealed record Correction(decimal Amount);

    public static void AddBusiness(this IServiceCollection services)
    {
        services.AddScoped<Clients>();
        services.AddScoped<Catalogs>();
        services.AddScoped<Contracts>();
        services.AddScoped<Payments>();
        services.AddScoped<IClientQueries, ClientRepository>();
        services.AddScoped<ICatalogRepository, CatalogRepository>();
        services.AddScoped<IContractQueries, ContractQueries>();
        services.AddScoped<IPaymentQueries, PaymentQueries>();
        services.AddScoped<IBusinessTransactions, BusinessTransactions>();
    }

    public static void MapBusiness(this WebApplication app)
    {
        MapClients(app);
        MapCatalogs(app);
        MapContracts(app);
        MapPayments(app);
    }

    private static void MapClients(WebApplication app)
    {
        var clients = app.MapGroup("/api/clients").RequireAuthorization(p => p.RequireRole("CAJERO")).WithTags("Clientes");

        clients.MapGet("", async (string? identification, Clients useCases) => Results.Ok(await useCases.List(identification)))
            .RequireMenu(ClientReadMenus);
        clients.MapGet("/{id:int}", async (int id, Clients useCases) => Results.Ok(await useCases.Get(id)))
            .RequireMenu("/clients");
        clients.MapPost("", async (ClientInput input, ClaimsPrincipal user, Clients useCases) =>
        {
            var client = await useCases.Create(input, Cashier(user));
            return Results.Created($"/api/clients/{client.Id}", client);
        }).RequireMenu("/clients");
        clients.MapPost("/import", async (ClientInput?[] rows, ClaimsPrincipal user, Clients useCases) =>
            Results.Ok(new { imported = await useCases.Import(rows, Cashier(user)) }))
            .RequireMenu("/clients");
        clients.MapPut("/{id:int}", async (int id, ClientInput input, ClaimsPrincipal user, Clients useCases) =>
            Results.Ok(await useCases.Update(id, input, Cashier(user))))
            .RequireMenu("/clients");
        clients.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, Clients useCases) =>
        {
            await useCases.Remove(id, Cashier(user));
            return Results.NoContent();
        }).RequireMenu("/clients");
    }

    private static string[] ClientReadMenus(HttpContext context) =>
        string.IsNullOrWhiteSpace(context.Request.Query["identification"].ToString())
            ? ["/clients"]
            : ["/clients", "/cash"];

    private static void MapCatalogs(WebApplication app)
    {
        var services = app.MapGroup("/api/services").RequireAuthorization().WithTags("Servicios");

        services.MapGet("", async (Catalogs useCases) => Results.Ok(await useCases.Services()))
            .RequireMenu("/cash", "/assignments");
        services.MapGet("/{id:int}", async (int id, Catalogs useCases) => Results.Ok(await useCases.Service(id)))
            .RequireMenu("/cash", "/assignments");
        services.MapPost("", async (ServiceInput input, Catalogs useCases) =>
        {
            var service = await useCases.CreateService(input);
            return Results.Created($"/api/services/{service.Id}", service);
        }).RequireAuthorization(p => p.RequireRole("ADMIN")).RequireMenu("/assignments");
        services.MapPut("/{id:int}", async (int id, ServiceInput input, Catalogs useCases) =>
            Results.Ok(await useCases.UpdateService(id, input)))
            .RequireAuthorization(p => p.RequireRole("ADMIN")).RequireMenu("/assignments");
        services.MapDelete("/{id:int}", async (int id, Catalogs useCases) =>
        {
            await useCases.DisableService(id);
            return Results.NoContent();
        }).RequireAuthorization(p => p.RequireRole("ADMIN")).RequireMenu("/assignments");

        var methods = app.MapGroup("/api/payment-methods").RequireAuthorization().WithTags("Formas de pago");

        methods.MapGet("", async (Catalogs useCases) => Results.Ok(await useCases.Methods()))
            .RequireMenu("/cash", "/assignments");
        methods.MapGet("/{id:int}", async (int id, Catalogs useCases) => Results.Ok(await useCases.Method(id)))
            .RequireMenu("/cash", "/assignments");
        methods.MapPost("", async (PaymentMethodInput input, Catalogs useCases) =>
        {
            var method = await useCases.CreateMethod(input);
            return Results.Created($"/api/payment-methods/{method.Id}", method);
        }).RequireAuthorization(p => p.RequireRole("ADMIN")).RequireMenu("/assignments");
        methods.MapPut("/{id:int}", async (int id, PaymentMethodInput input, Catalogs useCases) =>
            Results.Ok(await useCases.UpdateMethod(id, input)))
            .RequireAuthorization(p => p.RequireRole("ADMIN")).RequireMenu("/assignments");
        methods.MapDelete("/{id:int}", async (int id, Catalogs useCases) =>
        {
            await useCases.DisableMethod(id);
            return Results.NoContent();
        }).RequireAuthorization(p => p.RequireRole("ADMIN")).RequireMenu("/assignments");
    }

    private static void MapContracts(WebApplication app)
    {
        var contracts = app.MapGroup("/api/contracts")
            .RequireAuthorization(p => p.RequireRole("CAJERO")).RequireMenu("/cash").WithTags("Contratos");

        contracts.MapGet("", async (int? clientId, Contracts useCases) => Results.Ok(await useCases.List(clientId)));
        contracts.MapGet("/{id:int}", async (int id, Contracts useCases) => Results.Ok(await useCases.Get(id)));
        contracts.MapPost("", async (NewContract input, ClaimsPrincipal user, Contracts useCases) =>
        {
            var contract = await useCases.Create(input, Cashier(user));
            return Results.Created($"/api/contracts/{contract.Id}", contract);
        });
        contracts.MapPost("/{id:int}/payments", async (int id, NewPayment input, ClaimsPrincipal user, Contracts useCases) =>
            Results.Ok(await useCases.Pay(id, input, Cashier(user))));
        contracts.MapPost("/{id:int}/replace", async (int id, Replacement input, ClaimsPrincipal user, Contracts useCases) =>
        {
            var renewed = await useCases.Replace(id, input, Cashier(user));
            return Results.Created($"/api/contracts/{renewed.Id}", renewed);
        });
        contracts.MapPut("/{id:int}/payment-method", async (int id, ChangePaymentMethod input, ClaimsPrincipal user, Contracts useCases) =>
            Results.Ok(await useCases.ChangeMethod(id, input, Cashier(user))));
        contracts.MapDelete("/{id:int}", async (int id, int turnId, ClaimsPrincipal user, Contracts useCases) =>
            Results.Ok(await useCases.Cancel(id, turnId, Cashier(user))));
    }

    private static void MapPayments(WebApplication app)
    {
        var payments = app.MapGroup("/api/payments")
            .RequireAuthorization(p => p.RequireRole("CAJERO")).RequireMenu("/cash").WithTags("Pagos");

        payments.MapGet("", async (int? contractId, Payments useCases) => Results.Ok(await useCases.List(contractId)));
        payments.MapGet("/{id:int}", async (int id, Payments useCases) => Results.Ok(await useCases.Get(id)));
        payments.MapPut("/{id:int}", async (int id, Correction input, ClaimsPrincipal user, Payments useCases) =>
            Results.Ok(await useCases.Correct(id, input.Amount, Cashier(user))));
        payments.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, Payments useCases) =>
        {
            await useCases.Void(id, Cashier(user));
            return Results.NoContent();
        });
    }

    private static BusinessActor Cashier(ClaimsPrincipal user) => new(user.ActorId(), Operations.SessionId(user));
}
