namespace Caja;

internal sealed class Catalogs(ICatalogRepository repository)
{
    public Task<IEnumerable<ServiceView>> Services() => repository.Services();

    public async Task<ServiceView> Service(int id) =>
        await repository.Service(id) ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Servicio no encontrado.");

    public Task<ServiceView> CreateService(ServiceInput input) => repository.CreateService(BusinessRules.Normalize(input));

    public async Task<ServiceView> UpdateService(int id, ServiceInput input) =>
        await repository.UpdateService(id, BusinessRules.Normalize(input))
        ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Servicio activo no encontrado.");

    public async Task DisableService(int id)
    {
        if (!await repository.DisableService(id))
            throw new ApplicationError(ApplicationErrorKind.NotFound, "Servicio no encontrado.");
    }

    public Task<IEnumerable<PaymentMethodView>> Methods() => repository.Methods();

    public async Task<PaymentMethodView> Method(int id) =>
        await repository.Method(id) ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Forma de pago no encontrada.");

    public Task<PaymentMethodView> CreateMethod(PaymentMethodInput input) =>
        repository.CreateMethod(BusinessRules.Text(input.Name, "El nombre", 1, 100));

    public async Task<PaymentMethodView> UpdateMethod(int id, PaymentMethodInput input) =>
        await repository.UpdateMethod(id, BusinessRules.Text(input.Name, "El nombre", 1, 100))
        ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Forma de pago activa no encontrada.");

    public async Task DisableMethod(int id)
    {
        if (!await repository.DisableMethod(id))
            throw new ApplicationError(ApplicationErrorKind.NotFound, "Forma de pago no encontrada.");
    }
}
