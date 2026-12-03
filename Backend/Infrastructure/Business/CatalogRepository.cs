using Dapper;
using Npgsql;

namespace Caja;

internal sealed class CatalogRepository(NpgsqlDataSource source) : ICatalogRepository
{
    private const string ServiceColumns = "id,name,description,equipment,speed_mbps AS SpeedMbps,price,active";
    private const string MethodColumns = "id,name,active";

    public async Task<IEnumerable<ServiceView>> Services()
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.QueryAsync<ServiceView>($"SELECT {ServiceColumns} FROM services ORDER BY id");
    }

    public async Task<ServiceView?> Service(int id)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.QuerySingleOrDefaultAsync<ServiceView>($"SELECT {ServiceColumns} FROM services WHERE id=@id", new { id });
    }

    public async Task<ServiceView> CreateService(ServiceInput input)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.QuerySingleAsync<ServiceView>($"""
            INSERT INTO services(name,description,equipment,speed_mbps,price)
            VALUES (@Name,@Description,@Equipment,@SpeedMbps,@Price) RETURNING {ServiceColumns}
            """, input);
    }

    public async Task<ServiceView?> UpdateService(int id, ServiceInput input)
    {
        var values = new DynamicParameters(input);
        values.Add("id", id);
        await using var db = await source.OpenConnectionAsync();
        return await db.QuerySingleOrDefaultAsync<ServiceView>($"""
            UPDATE services SET name=@Name,description=@Description,equipment=@Equipment,speed_mbps=@SpeedMbps,price=@Price
            WHERE id=@id AND active RETURNING {ServiceColumns}
            """, values);
    }

    public async Task<bool> DisableService(int id)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.ExecuteAsync("UPDATE services SET active=false WHERE id=@id", new { id }) != 0;
    }

    public async Task<IEnumerable<PaymentMethodView>> Methods()
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.QueryAsync<PaymentMethodView>($"SELECT {MethodColumns} FROM payment_methods ORDER BY id");
    }

    public async Task<PaymentMethodView?> Method(int id)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.QuerySingleOrDefaultAsync<PaymentMethodView>($"SELECT {MethodColumns} FROM payment_methods WHERE id=@id", new { id });
    }

    public async Task<PaymentMethodView> CreateMethod(string name)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.QuerySingleAsync<PaymentMethodView>($"""
            INSERT INTO payment_methods(name) VALUES (@name) RETURNING {MethodColumns}
            """, new { name });
    }

    public async Task<PaymentMethodView?> UpdateMethod(int id, string name)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.QuerySingleOrDefaultAsync<PaymentMethodView>($"""
            UPDATE payment_methods SET name=@name WHERE id=@id AND active RETURNING {MethodColumns}
            """, new { name, id });
    }

    public async Task<bool> DisableMethod(int id)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.ExecuteAsync("UPDATE payment_methods SET active=false WHERE id=@id", new { id }) != 0;
    }
}
