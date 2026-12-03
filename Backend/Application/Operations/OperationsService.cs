using static Caja.OperationsAccess;

namespace Caja;

internal sealed class OperationsService(IOperationsStore store)
{
    internal Task<IEnumerable<BoxView>> ListBoxes(OperationsActor actor) => store.Boxes(null, actor);

    internal async Task<BoxView> GetBox(int id, OperationsActor actor) =>
        (await store.Boxes(id, actor)).SingleOrDefault()
            ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Caja no encontrada.");

    internal Task<int> CreateBox(string? name) => store.CreateBox(BoxRules.Name(name));

    internal async Task RenameBox(int id, string? name)
    {
        if (!await store.RenameBox(id, BoxRules.Name(name)))
            throw new ApplicationError(ApplicationErrorKind.NotFound, "Caja no encontrada.");
    }

    internal Task DeleteBox(int id) => store.InTransaction(async work =>
    {
        var box = await LockBox(work, id);
        if (await work.LiveOperator(box.SessionId) is not null)
            throw new ApplicationError(ApplicationErrorKind.Conflict, "Cierra la caja antes de desactivarla.");
        if (await work.HasUnfinishedTickets(id))
            throw new ApplicationError(ApplicationErrorKind.Conflict, "Reasigna o cancela los turnos abiertos antes de desactivar la caja.");
        await work.DeactivateBox(id);
    });

    internal Task AssignCashiers(int id, int[]? requestedCashiers) => store.InTransaction(async work =>
    {
        var cashierIds = BoxRules.Assignment(requestedCashiers);
        var box = await LockBox(work, id);
        var operatorId = await work.LiveOperator(box.SessionId);
        if (operatorId.HasValue && !cashierIds.Contains(operatorId.Value))
            throw new ApplicationError(ApplicationErrorKind.Conflict, "El cajero tiene la caja abierta.");
        if (!operatorId.HasValue && box.SessionId.HasValue)
        {
            await work.RequeueInProgress(id);
            await work.ClearSession(id);
        }
        if (await work.CountActiveCashiers(cashierIds) != cashierIds.Length)
            throw new ApplicationError(ApplicationErrorKind.Invalid, "Selecciona únicamente cajeros activos.");
        if (await work.HasTicketsOutsideAssignment(id, cashierIds))
            throw new ApplicationError(ApplicationErrorKind.Conflict, "Reasigna los turnos pendientes de los cajeros que deseas retirar.");
        await work.SetAssignment(id, cashierIds);
    });

    internal Task OpenBox(int id, OperationsActor actor) => store.InTransaction(async work =>
    {
        var box = await LockBox(work, id);
        await RequireAssignedCashier(work, id, actor.Id, ApplicationErrorKind.Forbidden);
        var operatorId = await work.LiveOperator(box.SessionId);
        if (operatorId.HasValue && box.SessionId != actor.SessionId)
            throw new ApplicationError(ApplicationErrorKind.Conflict, "La caja está abierta en otra sesión.");
        if (!await work.LiveSession(actor.SessionId, actor.Id))
            throw new ApplicationError(ApplicationErrorKind.Unauthorized, "La sesión ha caducado.");
        if (box.SessionId != actor.SessionId)
        {
            await work.RequeueInProgress(id);
            await work.SetSession(id, actor.SessionId);
        }
    });

    internal Task CloseBox(int id, OperationsActor actor) => store.InTransaction(async work =>
    {
        var box = await LockBox(work, id);
        await RequireOperator(work, box, actor.Id, actor.SessionId);
        await work.RequeueInProgress(id);
        await work.ClearSession(id);
    });

    internal Task<IEnumerable<TicketView>> ListTickets(OperationsActor actor) => store.Tickets(null, actor);

    internal async Task<TicketView> GetTicket(int id, OperationsActor actor) =>
        (await store.Tickets(id, actor)).SingleOrDefault()
            ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Turno no encontrado.");

    internal Task<int> CreateTicket(TicketInput input, int managerId) => store.InTransaction(async work =>
    {
        var type = TicketRules.RequireType(input.Type);
        await LockBox(work, input.BoxId);
        await RequireAssignedCashier(work, input.BoxId, input.CashierId, ApplicationErrorKind.Invalid);
        return await work.CreateTicket(input, type, managerId);
    });

    internal Task EditTicket(int id, TicketInput input, int managerId) => store.InTransaction(async work =>
    {
        var type = TicketRules.RequireType(input.Type);
        var (_, ticket) = await LockTicket(work, id, input.BoxId);
        RequireCreator(ticket, managerId);
        TicketRules.RequirePending(ticket.Status);
        await RequireAssignedCashier(work, input.BoxId, input.CashierId, ApplicationErrorKind.Invalid);
        await work.EditTicket(id, input, type);
    });

    internal Task CancelTicket(int id, int managerId) => store.InTransaction(async work =>
    {
        var (_, ticket) = await LockTicket(work, id);
        RequireCreator(ticket, managerId);
        TicketRules.RequirePending(ticket.Status);
        await work.SetTicketStatus(id, "CANCELADO");
    });

    internal Task StartTicket(int id, OperationsActor actor) => store.InTransaction(async work =>
    {
        var (box, ticket) = await LockTicket(work, id);
        RequireCashier(ticket, actor.Id);
        await RequireOperator(work, box, actor.Id, actor.SessionId);
        TicketRules.RequirePending(ticket.Status);
        if (await work.HasTicketInProgress(box.Id))
            throw new ApplicationError(ApplicationErrorKind.Conflict, "Finaliza el turno en atención antes de iniciar otro.");
        await work.SetTicketStatus(id, TicketRules.InProgress);
    });

    private static void RequireCreator(TicketView ticket, int managerId)
    {
        if (ticket.ManagerId != managerId)
            throw new ApplicationError(ApplicationErrorKind.Forbidden, "El turno pertenece a otro gestor.");
    }
}
