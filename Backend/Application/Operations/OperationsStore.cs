namespace Caja;

internal sealed record OperationsActor(int Id, string Role, Guid SessionId);
internal sealed record TicketInput(int BoxId, int CashierId, string? Type);
internal sealed record TicketView(int Id, string Code, string Type, int BoxId, int ManagerId, int CashierId,
    DateTime CreatedAt, DateTime? AttendedAt, string Status);
internal sealed record LockedBox(int Id, Guid? SessionId);

internal sealed class BoxView
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public bool Active { get; init; }
    public int[] CashierIds { get; init; } = [];
    public int? OperatorId { get; init; }
    public bool OwnedBySession { get; init; }
}

internal interface IOperationsStore
{
    Task<T> InTransaction<T>(Func<IOperationsTransaction, Task<T>> work);
    Task InTransaction(Func<IOperationsTransaction, Task> work);
    Task<IEnumerable<BoxView>> Boxes(int? id, OperationsActor actor);
    Task<IEnumerable<TicketView>> Tickets(int? id, OperationsActor actor);
    Task<int> CreateBox(string name);
    Task<bool> RenameBox(int id, string name);
}

internal interface IOperationsTransaction
{
    Task<LockedBox?> LockBox(int id);
    Task<LockedBox?> LockOpenBox(Guid sessionId);
    Task<int?> LiveOperator(Guid? sessionId);
    Task<bool> LiveSession(Guid sessionId, int cashierId);
    Task ClearSession(int id);
    Task SetSession(int id, Guid sessionId);
    Task RequeueInProgress(int boxId);
    Task<bool> HasUnfinishedTickets(int boxId);
    Task DeactivateBox(int id);
    Task<int> CountActiveCashiers(int[] cashierIds);
    Task<bool> HasTicketsOutsideAssignment(int id, int[] cashierIds);
    Task SetAssignment(int id, int[] cashierIds);
    Task<bool> AssignedCashier(int boxId, int cashierId);
    Task<int?> TicketBox(int id);
    Task<TicketView> LockTicket(int id);
    Task<int> CreateTicket(TicketInput input, string type, int managerId);
    Task EditTicket(int id, TicketInput input, string type);
    Task SetTicketStatus(int id, string status);
    Task<bool> HasTicketInProgress(int boxId);
    Task CompleteTicket(int ticketId);
}
