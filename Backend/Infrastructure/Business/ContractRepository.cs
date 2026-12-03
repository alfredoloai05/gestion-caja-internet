using System.Globalization;
using Dapper;
using Npgsql;

namespace Caja;

internal sealed class ContractQueries(NpgsqlDataSource source) : IContractQueries
{
    public async Task<IEnumerable<ContractView>> List(int? clientId)
    {
        await using var db = await source.OpenConnectionAsync();
        return await new ContractRepository(db).List(clientId);
    }

    public async Task<ContractView?> Get(int id)
    {
        await using var db = await source.OpenConnectionAsync();
        return await new ContractRepository(db).Get(id);
    }
}

internal sealed class ContractRepository(NpgsqlConnection db, NpgsqlTransaction? transaction = null) : IContractChanges
{
    private const string Columns = """
        id, client_id AS ClientId, service_id AS ServiceId, payment_method_id AS PaymentMethodId,
        to_char(start_date,'YYYY-MM-DD') AS StartDate, to_char(end_date,'YYYY-MM-DD') AS EndDate,
        status, previous_contract_id AS PreviousContractId
        """;
    private const string PaymentColumns = "id,contract_id AS ContractId,amount,paid_at AS PaidAt,turn_id AS TurnId";

    public Task LinkTicket(int turnId, int clientId) => db.ExecuteAsync(
        "INSERT INTO ticket_clients(turn_id,client_id) VALUES (@turnId,@clientId)", new { turnId, clientId }, transaction);

    public Task<IEnumerable<ContractView>> List(int? clientId) =>
        db.QueryAsync<ContractView>($"""
            SELECT {Columns} FROM contracts
            WHERE (@clientId::int IS NULL OR client_id=@clientId) ORDER BY id DESC
            """, new { clientId }, transaction);

    public Task<ContractView?> Get(int id) =>
        db.QuerySingleOrDefaultAsync<ContractView>($"SELECT {Columns} FROM contracts WHERE id=@id", new { id }, transaction);

    public async Task RequireClient(int id)
    {
        var client = await db.QuerySingleOrDefaultAsync<int?>("""
            SELECT c.id FROM clients c JOIN app_users u ON u.id=c.user_id
            WHERE c.id=@id AND u.status='ACTIVE' FOR SHARE OF c,u
            """, new { id }, transaction);
        if (client is null) throw new ApplicationError(ApplicationErrorKind.NotFound, "Cliente activo no encontrado.");
    }

    public Task<int> PreviousSpeed(int id) => db.QuerySingleAsync<int>(
        "SELECT speed_mbps FROM services WHERE id=@id FOR SHARE", new { id }, transaction);

    public Task<PaymentReceipt> InsertPayment(ContractPayment payment) =>
        db.QuerySingleAsync<PaymentReceipt>($"""
            INSERT INTO payments(contract_id,amount,turn_id) VALUES (@ContractId,@Amount,@TurnId) RETURNING {PaymentColumns}
            """, payment, transaction);

    public async Task<ServiceContract> LoadForUpdate(int id)
    {
        var item = await db.QuerySingleOrDefaultAsync<ContractView>(
            $"SELECT {Columns} FROM contracts WHERE id=@id FOR UPDATE", new { id }, transaction)
            ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Contrato no encontrado.");
        return new ServiceContract(item.Id, item.ClientId, item.ServiceId, item.PaymentMethodId,
            AsDate(item.StartDate), AsDate(item.EndDate), item.Status, item.PreviousContractId);
    }

    public async Task<int> RequireService(int id) =>
        await db.QuerySingleOrDefaultAsync<int?>(
            "SELECT speed_mbps FROM services WHERE id=@id AND active FOR SHARE", new { id }, transaction)
        ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Servicio activo no encontrado.");

    public async Task RequireMethod(int id)
    {
        if (await db.QuerySingleOrDefaultAsync<int?>(
            "SELECT id FROM payment_methods WHERE id=@id AND active FOR SHARE", new { id }, transaction) is null)
            throw new ApplicationError(ApplicationErrorKind.NotFound, "Forma de pago activa no encontrada.");
    }

    public Task<ContractView> Insert(ServiceContract contract, int turnId) =>
        db.QuerySingleAsync<ContractView>($"""
            INSERT INTO contracts(client_id,service_id,payment_method_id,start_date,end_date,status,previous_contract_id,turn_id)
            VALUES (@ClientId,@ServiceId,@PaymentMethodId,CAST(@start AS date),CAST(@endDate AS date),@Status,@PreviousContractId,@turnId)
            RETURNING {Columns}
            """, new
            {
                contract.ClientId, contract.ServiceId, contract.PaymentMethodId, start = ToIso(contract.StartDate),
                endDate = ToIso(contract.EndDate), contract.Status, contract.PreviousContractId, turnId
            }, transaction);

    public Task<ContractView> SaveChanges(ServiceContract contract) =>
        db.QuerySingleAsync<ContractView>($"""
            UPDATE contracts SET status=@Status, end_date=CAST(@endDate AS date), payment_method_id=@PaymentMethodId
            WHERE id=@Id RETURNING {Columns}
            """, new { contract.Status, endDate = ToIso(contract.EndDate), contract.PaymentMethodId, contract.Id }, transaction);

    private static string ToIso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static DateOnly AsDate(string date) => DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
