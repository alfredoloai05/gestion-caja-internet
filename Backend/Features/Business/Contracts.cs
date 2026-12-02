using System.Security.Claims;
using Npgsql;

namespace Caja;

internal static class Contracts
{
    public static async Task<IResult> List(int? clientId, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        return Results.Ok(await new ContractRepository(db).List(clientId));
    }

    public static async Task<IResult> Get(int id, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        return Results.Ok(await new ContractRepository(db).Get(id));
    }

    public static Task<IResult> Create(NewContract input, ClaimsPrincipal actor, NpgsqlDataSource source)
    {
        return Attend(source, actor, input.TurnId, "AC", async (repository, today) =>
        {
            var proposed = ServiceContract.Open(input.ClientId, input.ServiceId, input.PaymentMethodId, today, input.EndDate);
            await repository.RequireClient(input.ClientId);
            await repository.RequireService(input.ServiceId);
            await repository.RequireMethod(input.PaymentMethodId);
            var contract = await repository.Insert(proposed, input.TurnId);
            return (Results.Created($"/api/contracts/{contract.Id}", contract), contract.ClientId);
        });
    }

    public static Task<IResult> Pay(int id, NewPayment input, ClaimsPrincipal actor, NpgsqlDataSource source)
    {
        return Attend(source, actor, input.TurnId, "PS", async (repository, today) =>
        {
            var contract = await repository.LoadForUpdate(id);
            var payment = contract.RegisterPayment(today, input.Amount, input.TurnId);
            var receipt = await repository.InsertPayment(payment);
            return (Results.Ok(receipt), contract.ClientId);
        });
    }

    public static Task<IResult> Replace(int id, Replacement input, ClaimsPrincipal actor, NpgsqlDataSource source)
    {
        return Attend(source, actor, input.TurnId, "CS", async (repository, today) =>
        {
            var old = await repository.LoadForUpdate(id);
            var newSpeed = await repository.RequireService(input.ServiceId);
            var oldSpeed = await repository.PreviousSpeed(old.ServiceId);
            var (previous, renewal) = old.Renew(today, input.ServiceId, oldSpeed, newSpeed);
            await repository.SaveChanges(previous);
            var renewed = await repository.Insert(renewal, input.TurnId);
            return (Results.Created($"/api/contracts/{renewed.Id}", renewed), renewed.ClientId);
        });
    }

    public static Task<IResult> ChangeMethod(int id, ChangePaymentMethod input, ClaimsPrincipal actor, NpgsqlDataSource source)
    {
        return Attend(source, actor, input.TurnId, "FP", async (repository, today) =>
        {
            var old = await repository.LoadForUpdate(id);
            var change = old.ChangePaymentMethod(today, input.PaymentMethodId);
            await repository.RequireMethod(change.PaymentMethodId);
            var updated = await repository.SaveChanges(change);
            return (Results.Ok(updated), updated.ClientId);
        });
    }

    public static Task<IResult> Cancel(int id, int turnId, ClaimsPrincipal actor, NpgsqlDataSource source)
    {
        return Attend(source, actor, turnId, "CC", async (repository, today) =>
        {
            var old = await repository.LoadForUpdate(id);
            var cancelled = await repository.SaveChanges(old.Cancel(today));
            return (Results.Ok(cancelled), cancelled.ClientId);
        });
    }

    private static async Task<IResult> Attend(NpgsqlDataSource source, ClaimsPrincipal actor, int turnId, string type,
        Func<ContractRepository, DateOnly, Task<(IResult Response, int ClientId)>> action)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await Operations.CompleteTicketAsync(db, tx, turnId, actor.ActorId(), type, Operations.SessionId(actor));
        var repository = new ContractRepository(db, tx);
        var (result, clientId) = await action(repository, BusinessRules.Today);
        await repository.LinkTicket(turnId, clientId);
        await tx.CommitAsync();
        return result;
    }
}
