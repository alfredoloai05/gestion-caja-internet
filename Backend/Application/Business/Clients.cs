namespace Caja;

internal sealed class Clients(IClientQueries queries, IBusinessTransactions transactions)
{
    public Task<IEnumerable<ClientView>> List(string? identification) =>
        queries.List(identification is null ? null : BusinessRules.Document(identification));

    public async Task<ClientView> Get(int id) =>
        await queries.Get(id) ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Cliente no encontrado.");

    public Task<ClientView> Create(ClientInput input, BusinessActor actor) =>
        transactions.Execute<ClientView>(async transaction =>
        {
            await transaction.RequireOpenBox(actor);
            try
            {
                return await transaction.Clients.Insert(BusinessRules.Normalize(input), actor.Id);
            }
            catch (ClientDuplicateException)
            {
                throw new ApplicationError(ApplicationErrorKind.Conflict, "El registro ya existe.");
            }
        });

    public Task<int> Import(ClientInput?[] rows, BusinessActor actor)
    {
        if (rows.Length is < 1 or > 1000)
            throw new ApplicationError(ApplicationErrorKind.Invalid, "Envía entre 1 y 1000 clientes por archivo.");

        return transactions.Execute<int>(async transaction =>
        {
            await transaction.RequireOpenBox(actor);
            for (var i = 0; i < rows.Length; i++)
            {
                try
                {
                    var input = rows[i] ?? throw new ApplicationError(ApplicationErrorKind.Invalid, "Fila vacía.");
                    await transaction.Clients.Insert(BusinessRules.Normalize(input), actor.Id);
                }
                catch (DomainRuleException error)
                {
                    throw new ApplicationError(ApplicationErrorKind.Invalid, $"Fila {i + 2}: {error.Message}");
                }
                catch (ApplicationError error)
                {
                    throw new ApplicationError(error.Kind, $"Fila {i + 2}: {error.Message}");
                }
                catch (ClientDuplicateException)
                {
                    throw new ApplicationError(ApplicationErrorKind.Conflict,
                        $"Fila {i + 2}: la identificación o el correo ya está registrado.");
                }
            }

            return rows.Length;
        });
    }

    public Task<ClientView> Update(int id, ClientInput raw, BusinessActor actor)
    {
        var input = BusinessRules.Normalize(raw);
        return transactions.Execute<ClientView>(async transaction =>
        {
            await transaction.RequireOpenBox(actor);
            return await transaction.Clients.Update(id, input);
        });
    }

    public Task Remove(int id, BusinessActor actor) =>
        transactions.Execute(async transaction =>
        {
            await transaction.RequireOpenBox(actor);
            await transaction.Clients.Deactivate(id);
        });
}
