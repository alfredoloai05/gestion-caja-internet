namespace Caja;

internal interface IClientQueries
{
    Task<IEnumerable<ClientView>> List(string? identification);
    Task<ClientView?> Get(int id);
}

internal interface ICatalogRepository
{
    Task<IEnumerable<ServiceView>> Services();
    Task<ServiceView?> Service(int id);
    Task<ServiceView> CreateService(ServiceInput input);
    Task<ServiceView?> UpdateService(int id, ServiceInput input);
    Task<bool> DisableService(int id);
    Task<IEnumerable<PaymentMethodView>> Methods();
    Task<PaymentMethodView?> Method(int id);
    Task<PaymentMethodView> CreateMethod(string name);
    Task<PaymentMethodView?> UpdateMethod(int id, string name);
    Task<bool> DisableMethod(int id);
}

internal interface IContractQueries
{
    Task<IEnumerable<ContractView>> List(int? clientId);
    Task<ContractView?> Get(int id);
}

internal interface IPaymentQueries
{
    Task<IEnumerable<PaymentView>> List(int? contractId);
    Task<PaymentDetail> Get(int id);
}

internal interface IBusinessTransactions
{
    Task<T> Execute<T>(Func<IBusinessTransaction, Task<T>> work);
    Task Execute(Func<IBusinessTransaction, Task> work);
}

internal interface IBusinessTransaction
{
    IClientChanges Clients { get; }
    IContractChanges Contracts { get; }
    IPaymentChanges Payments { get; }

    Task RequireOpenBox(BusinessActor actor);
    Task RequireBoxSession(int boxId, BusinessActor actor);
    Task CompleteTicket(int turnId, string type, BusinessActor actor);
}

internal interface IClientChanges
{
    Task<ClientView> Insert(ClientInput input, int actorId);
    Task<ClientView> Update(int id, ClientInput input);
    Task Deactivate(int id);
}

internal interface IContractChanges
{
    Task LinkTicket(int turnId, int clientId);
    Task RequireClient(int id);
    Task<int> RequireService(int id);
    Task<int> PreviousSpeed(int id);
    Task RequireMethod(int id);
    Task<ServiceContract> LoadForUpdate(int id);
    Task<ContractView> Insert(ServiceContract contract, int turnId);
    Task<ContractView> SaveChanges(ServiceContract contract);
    Task<PaymentReceipt> InsertPayment(ContractPayment payment);
}

internal interface IPaymentChanges
{
    Task<PaymentOperator?> FindOperator(int id);
    Task<PaymentView> Lock(int id);
    Task<PaymentDetail> Detail(int id);
    Task AddAdjustment(int id, string action, decimal amount, BusinessActor actor);
}

internal sealed class ClientDuplicateException(Exception innerException)
    : Exception("La identificación o el correo ya está registrado.", innerException)
{
}
