using Dapper;
using Npgsql;

namespace Caja;

internal sealed class ClientRepository(NpgsqlDataSource source, Privacy privacy) : IClientQueries
{
    private const string SelectClient = """
        SELECT
        c.id, c.user_id AS UserId, c.first_name AS FirstName, c.last_name AS LastName,
        u.identification_enc AS IdentificationCipher, u.email_enc AS EmailCipher,
        c.phone, c.address, c.address_reference AS AddressReference, (u.status='ACTIVE') AS active
        FROM clients c JOIN app_users u ON u.id=c.user_id
        """;

    private sealed record Stored(int Id, int UserId, string FirstName, string LastName, string IdentificationCipher,
        string EmailCipher, string Phone, string Address, string AddressReference, bool Active);

    private static ClientView Reveal(Stored row, Privacy privacy) =>
        new(row.Id, row.FirstName, row.LastName, privacy.Decrypt(row.IdentificationCipher), privacy.Decrypt(row.EmailCipher),
            row.Phone, row.Address, row.AddressReference, row.Active);

    public async Task<IEnumerable<ClientView>> List(string? identification)
    {
        await using var db = await source.OpenConnectionAsync();
        var lookup = identification is null ? null : privacy.BlindIndex(identification);
        var rows = await db.QueryAsync<Stored>($"""
            {SelectClient}
            WHERE (@lookup::text IS NULL OR u.identification_idx = @lookup)
            ORDER BY c.last_name, c.first_name, c.id
            """, new { lookup });
        return rows.Select(row => Reveal(row, privacy)).ToArray();
    }

    public async Task<ClientView?> Get(int id)
    {
        await using var db = await source.OpenConnectionAsync();
        var row = await db.QuerySingleOrDefaultAsync<Stored>($"{SelectClient} WHERE c.id=@id", new { id });
        return row is null ? null : Reveal(row, privacy);
    }

    internal sealed class Changes(NpgsqlConnection db, NpgsqlTransaction transaction, Privacy privacy, CustomerIdentity accounts)
        : IClientChanges
    {
        public async Task<ClientView> Insert(ClientInput input, int actorId)
        {
            try
            {
                var userId = await accounts.CreateAsync(db, transaction, input.Identification!, input.Email!, actorId);
                if (input.Active is false)
                    await accounts.UpdateAsync(db, transaction, userId, input.Identification!, input.Email!, false);

                var values = new DynamicParameters(input);
                values.Add("userId", userId);
                var id = await db.QuerySingleAsync<int>("""
                    INSERT INTO clients(user_id,first_name,last_name,phone,address,address_reference)
                    VALUES (@userId,@FirstName,@LastName,@Phone,@Address,@AddressReference) RETURNING id
                    """, values, transaction);
                return Reveal(await Lock(id), privacy);
            }
            catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                throw new ClientDuplicateException(error);
            }
        }

        public async Task<ClientView> Update(int id, ClientInput input)
        {
            var row = await Lock(id);
            var values = new DynamicParameters(input);
            values.Add("id", id);
            await accounts.UpdateAsync(db, transaction, row.UserId, input.Identification!, input.Email!, input.Active ?? row.Active);
            await db.ExecuteAsync("""
                UPDATE clients SET first_name=@FirstName,last_name=@LastName,phone=@Phone,address=@Address,
                    address_reference=@AddressReference WHERE id=@id
                """, values, transaction);
            return Reveal(await Lock(id), privacy);
        }

        public async Task Deactivate(int id)
        {
            var row = await Lock(id);
            await accounts.UpdateAsync(db, transaction, row.UserId, privacy.Decrypt(row.IdentificationCipher),
                privacy.Decrypt(row.EmailCipher), false);
        }

        private async Task<Stored> Lock(int id) =>
            await db.QuerySingleOrDefaultAsync<Stored>($"{SelectClient} WHERE c.id=@id FOR UPDATE", new { id }, transaction)
            ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Cliente no encontrado.");
    }
}
