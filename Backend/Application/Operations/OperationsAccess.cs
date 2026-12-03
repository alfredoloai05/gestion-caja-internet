namespace Caja;

internal static class OperationsAccess
{
    internal static async Task<LockedBox> LockBox(IOperationsTransaction work, int id) =>
        await work.LockBox(id) ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Caja no encontrada.");

    internal static async Task RequireOperator(IOperationsTransaction work, LockedBox box, int cashierId, Guid sessionId)
    {
        if (box.SessionId != sessionId || !await work.LiveSession(sessionId, cashierId))
            throw new ApplicationError(ApplicationErrorKind.Conflict, "Abre la caja con tu sesión para realizar esta operación.");
    }

    internal static async Task RequireAssignedCashier(IOperationsTransaction work, int boxId, int cashierId, ApplicationErrorKind kind)
    {
        if (!await work.AssignedCashier(boxId, cashierId))
            throw new ApplicationError(kind, "El cajero no está activo o no está asignado a la caja.");
    }

    internal static async Task RequireBoxSessionAsync(IOperationsTransaction work, int boxId, int actorId, Guid sessionId) =>
        await RequireOperator(work, await LockBox(work, boxId), actorId, sessionId);

    internal static async Task RequireOpenBoxAsync(IOperationsTransaction work, int actorId, Guid sessionId)
    {
        var box = await work.LockOpenBox(sessionId)
            ?? throw new ApplicationError(ApplicationErrorKind.Conflict, "Abre una caja antes de modificar los datos de clientes.");
        await RequireOperator(work, box, actorId, sessionId);
    }

    // Las cajas se bloquean por ID antes del turno para mantener el orden de bloqueo.
    internal static async Task<(LockedBox Box, TicketView Ticket)> LockTicket(
        IOperationsTransaction work, int id, int? destination = null)
    {
        var original = await work.TicketBox(id)
            ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Turno no encontrado.");
        var ids = new[] { original, destination ?? original }.Distinct().Order();
        LockedBox box = null!;
        foreach (var boxId in ids)
        {
            var locked = await LockBox(work, boxId);
            if (boxId == original) box = locked;
        }
        var ticket = await work.LockTicket(id);
        if (ticket.BoxId != original)
            throw new ApplicationError(ApplicationErrorKind.Conflict, "El turno cambió de caja. Actualiza la lista.");
        if (ticket.Status == TicketRules.InProgress && await work.LiveOperator(box.SessionId) is null)
        {
            await work.RequeueInProgress(box.Id);
            await work.ClearSession(box.Id);
            ticket = ticket with { Status = TicketRules.Pending };
            box = box with { SessionId = null };
        }
        return (box, ticket);
    }

    internal static void RequireCashier(TicketView ticket, int cashierId)
    {
        if (ticket.CashierId != cashierId)
            throw new ApplicationError(ApplicationErrorKind.Forbidden, "El turno pertenece a otro cajero.");
    }

    internal static async Task CompleteTicketAsync(
        IOperationsTransaction work, int ticketId, int cashierId, string type, Guid sessionId)
    {
        var (box, ticket) = await LockTicket(work, ticketId);
        RequireCashier(ticket, cashierId);
        await RequireOperator(work, box, cashierId, sessionId);
        TicketRules.RequireProcess(ticket.Status, ticket.Type, type);
        await work.CompleteTicket(ticketId);
    }
}
