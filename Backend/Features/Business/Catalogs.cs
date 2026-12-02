using Dapper;
using Npgsql;

namespace Caja;

internal static class Catalogs
{
    private const string ServiceColumns = "id,name,description,equipment,speed_mbps AS SpeedMbps,price,active";
    private const string MethodColumns = "id,name,active";
    private sealed record ServiceView(int Id, string Name, string Description, string Equipment, int SpeedMbps, decimal Price, bool Active);
    private sealed record MethodView(int Id, string Name, bool Active);

    public static async Task<IResult> Services(NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        return Results.Ok(await db.QueryAsync<ServiceView>($"SELECT {ServiceColumns} FROM services ORDER BY id"));
    }

    public static async Task<IResult> Service(int id, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        var item = await db.QuerySingleOrDefaultAsync<ServiceView>($"SELECT {ServiceColumns} FROM services WHERE id=@id", new { id });
        return Results.Ok(item ?? throw new ApiError(404, "Servicio no encontrado."));
    }

    public static async Task<IResult> CreateService(ServiceInput raw, NpgsqlDataSource source)
    {
        var input = BusinessRules.Normalize(raw);
        await using var db = await source.OpenConnectionAsync();
        var item = await db.QuerySingleAsync<ServiceView>($"""
            INSERT INTO services(name,description,equipment,speed_mbps,price)
            VALUES (@Name,@Description,@Equipment,@SpeedMbps,@Price) RETURNING {ServiceColumns}
            """, input);
        return Results.Created($"/api/services/{item.Id}", item);
    }

    public static async Task<IResult> UpdateService(int id, ServiceInput raw, NpgsqlDataSource source)
    {
        var values = new DynamicParameters(BusinessRules.Normalize(raw));
        values.Add("id", id);
        await using var db = await source.OpenConnectionAsync();
        var item = await db.QuerySingleOrDefaultAsync<ServiceView>($"""
            UPDATE services SET name=@Name,description=@Description,equipment=@Equipment,speed_mbps=@SpeedMbps,price=@Price
            WHERE id=@id AND active RETURNING {ServiceColumns}
            """, values);
        return Results.Ok(item ?? throw new ApiError(404, "Servicio activo no encontrado."));
    }

    public static async Task<IResult> DisableService(int id, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        if (await db.ExecuteAsync("UPDATE services SET active=false WHERE id=@id", new { id }) == 0)
            throw new ApiError(404, "Servicio no encontrado.");
        return Results.NoContent();
    }

    public static async Task<IResult> Methods(NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        return Results.Ok(await db.QueryAsync<MethodView>($"SELECT {MethodColumns} FROM payment_methods ORDER BY id"));
    }

    public static async Task<IResult> Method(int id, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        var item = await db.QuerySingleOrDefaultAsync<MethodView>($"SELECT {MethodColumns} FROM payment_methods WHERE id=@id", new { id });
        return Results.Ok(item ?? throw new ApiError(404, "Forma de pago no encontrada."));
    }

    public static async Task<IResult> CreateMethod(PaymentMethodInput input, NpgsqlDataSource source)
    {
        var name = BusinessRules.Text(input.Name, "El nombre", 1, 100);
        await using var db = await source.OpenConnectionAsync();
        var item = await db.QuerySingleAsync<MethodView>($"""
            INSERT INTO payment_methods(name) VALUES (@name) RETURNING {MethodColumns}
            """, new { name });
        return Results.Created($"/api/payment-methods/{item.Id}", item);
    }

    public static async Task<IResult> UpdateMethod(int id, PaymentMethodInput input, NpgsqlDataSource source)
    {
        var name = BusinessRules.Text(input.Name, "El nombre", 1, 100);
        await using var db = await source.OpenConnectionAsync();
        var item = await db.QuerySingleOrDefaultAsync<MethodView>($"""
            UPDATE payment_methods SET name=@name WHERE id=@id AND active RETURNING {MethodColumns}
            """, new { name, id });
        return Results.Ok(item ?? throw new ApiError(404, "Forma de pago activa no encontrada."));
    }

    public static async Task<IResult> DisableMethod(int id, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        if (await db.ExecuteAsync("UPDATE payment_methods SET active=false WHERE id=@id", new { id }) == 0)
            throw new ApiError(404, "Forma de pago no encontrada.");
        return Results.NoContent();
    }
}
