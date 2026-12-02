namespace Caja;

public static class BusinessModule
{
    public static void MapBusiness(this WebApplication app)
    {
        var clients = app.MapGroup("/api/clients").RequireAuthorization(p => p.RequireRole("CAJERO")).WithTags("Clientes");
        clients.MapGet("", Clients.List);
        clients.MapGet("/{id:int}", Clients.Get);
        clients.MapPost("", Clients.Create);
        clients.MapPost("/import", Clients.Import);
        clients.MapPut("/{id:int}", Clients.Update);
        clients.MapDelete("/{id:int}", Clients.Remove);

        var services = app.MapGroup("/api/services").RequireAuthorization().WithTags("Servicios");
        services.MapGet("", Catalogs.Services);
        services.MapGet("/{id:int}", Catalogs.Service);
        services.MapPost("", Catalogs.CreateService).RequireAuthorization(p => p.RequireRole("ADMIN"));
        services.MapPut("/{id:int}", Catalogs.UpdateService).RequireAuthorization(p => p.RequireRole("ADMIN"));
        services.MapDelete("/{id:int}", Catalogs.DisableService).RequireAuthorization(p => p.RequireRole("ADMIN"));

        var methods = app.MapGroup("/api/payment-methods").RequireAuthorization().WithTags("Formas de pago");
        methods.MapGet("", Catalogs.Methods);
        methods.MapGet("/{id:int}", Catalogs.Method);
        methods.MapPost("", Catalogs.CreateMethod).RequireAuthorization(p => p.RequireRole("ADMIN"));
        methods.MapPut("/{id:int}", Catalogs.UpdateMethod).RequireAuthorization(p => p.RequireRole("ADMIN"));
        methods.MapDelete("/{id:int}", Catalogs.DisableMethod).RequireAuthorization(p => p.RequireRole("ADMIN"));

        var contracts = app.MapGroup("/api/contracts").RequireAuthorization(p => p.RequireRole("CAJERO")).WithTags("Contratos");
        contracts.MapGet("", Contracts.List);
        contracts.MapGet("/{id:int}", Contracts.Get);
        contracts.MapPost("", Contracts.Create);
        contracts.MapPost("/{id:int}/payments", Contracts.Pay);
        contracts.MapPost("/{id:int}/replace", Contracts.Replace);
        contracts.MapPut("/{id:int}/payment-method", Contracts.ChangeMethod);
        contracts.MapDelete("/{id:int}", Contracts.Cancel);

        var payments = app.MapGroup("/api/payments").RequireAuthorization(p => p.RequireRole("CAJERO")).WithTags("Pagos");
        payments.MapGet("", Payments.List);
        payments.MapGet("/{id:int}", Payments.Get);
        payments.MapPut("/{id:int}", Payments.Correct);
        payments.MapDelete("/{id:int}", Payments.Void);
    }
}
