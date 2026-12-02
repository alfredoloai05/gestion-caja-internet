using System.Globalization;
using Dapper;
using Npgsql;

namespace Caja;

internal sealed class ContractRepository(NpgsqlConnection db, NpgsqlTransaction? tx = null)
{
    private const string Columns = """
        id, client_id AS ClientId, service_id AS ServiceId, payment_method_id AS PaymentMethodId,
        to_char(start_date,'YYYY-MM-DD') AS StartDate, to_char(end_date,'YYYY-MM-DD') AS EndDate,
        status, previous_contract_id AS PreviousContractId
        """;
    private const string PaymentColumns = "id,contract_id AS ContractId,amount,paid_at AS PaidAt,turn_id AS TurnId";
    internal sealed record View(int Id, int ClientId, int ServiceId, int PaymentMethodId,
        string StartDate, string EndDate, string Status, int? PreviousContractId)
    {
        public ServiceContract ToDomain() => new(Id, ClientId, ServiceId, PaymentMethodId,
            AsDate(StartDate), AsDate(EndDate), Status, PreviousContractId);
    }
    internal sealed record Receipt(int Id, int ContractId, decimal Amount, DateTime PaidAt, int TurnId);

    public Task LinkTicket(int turnId, int clientId) => db.ExecuteAsync(
        "INSERT INTO ticket_clients(turn_id,client_id) VALUES (@turnId,@clientId)", new { turnId, clientId }, tx);

    public Task<IEnumerable<View>> List(int? clientId) =>
        db.QueryAsync<View>($"""
            SELECT {Columns} FROM contracts
            WHERE (@clientId::int IS NULL OR client_id=@clientId) ORDER BY id DESC
            """, new { clientId }, tx);

    public async Task<View> Get(int id) =>
        await db.QuerySingleOrDefaultAsync<View>($"SELECT {Columns} FROM contracts WHERE id=@id", new { id }, tx)
        ?? throw new ApiError(404, "Contrato no encontrado.");

    public async Task RequireClient(int id)
    {
        var client = await db.QuerySingleOrDefaultAsync<int?>("""
            SELECT c.id FROM clients c JOIN app_users u ON u.id=c.user_id
            WHERE c.id=@id AND u.status='ACTIVE' FOR SHARE OF c,u
            """, new { id }, tx);
        if (client is null) throw new ApiError(404, "Cliente activo no encontrado.");
    }

    public Task<int> PreviousSpeed(int id) => db.QuerySingleAsync<int>(
        "SELECT speed_mbps FROM services WHERE id=@id FOR SHARE", new { id }, tx);

    public Task<Receipt> InsertPayment(ContractPayment payment) =>
        db.QuerySingleAsync<Receipt>($"""
            INSERT INTO payments(contract_id,amount,turn_id) VALUES (@ContractId,@Amount,@TurnId) RETURNING {PaymentColumns}
            """, payment, tx);

    public async Task<ServiceContract> LoadForUpdate(int id)
    {
        var item = await db.QuerySingleOrDefaultAsync<View>($"SELECT {Columns} FROM contracts WHERE id=@id FOR UPDATE", new { id }, tx);
        if (item is null) throw new ApiError(404, "Contrato no encontrado.");
        return item.ToDomain();
    }

    public async Task<int> RequireService(int id) =>
        await db.QuerySingleOrDefaultAsync<int?>("SELECT speed_mbps FROM services WHERE id=@id AND active FOR SHARE", new { id }, tx)
        ?? throw new ApiError(404, "Servicio activo no encontrado.");

    public async Task RequireMethod(int id)
    {
        if (await db.QuerySingleOrDefaultAsync<int?>("SELECT id FROM payment_methods WHERE id=@id AND active FOR SHARE", new { id }, tx) is null)
            throw new ApiError(404, "Forma de pago activa no encontrada.");
    }

    public Task<View> Insert(ServiceContract contract, int turnId) =>
        db.QuerySingleAsync<View>($"""
            INSERT INTO contracts(client_id,service_id,payment_method_id,start_date,end_date,status,previous_contract_id,turn_id)
            VALUES (@ClientId,@ServiceId,@PaymentMethodId,CAST(@start AS date),CAST(@endDate AS date),@Status,@PreviousContractId,@turnId)
            RETURNING {Columns}
            """, new
            {
                contract.ClientId, contract.ServiceId, contract.PaymentMethodId, start = ToIso(contract.StartDate),
                endDate = ToIso(contract.EndDate), contract.Status, contract.PreviousContractId, turnId
            }, tx);

    public Task<View> SaveChanges(ServiceContract contract) =>
        db.QuerySingleAsync<View>($"""
            UPDATE contracts SET status=@Status, end_date=CAST(@endDate AS date), payment_method_id=@PaymentMethodId
            WHERE id=@Id RETURNING {Columns}
            """, new { contract.Status, endDate = ToIso(contract.EndDate), contract.PaymentMethodId, contract.Id }, tx);

    private static string ToIso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static DateOnly AsDate(string date) => DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
