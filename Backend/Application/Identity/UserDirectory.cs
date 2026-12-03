namespace Caja;

internal sealed record NewStaff(IdentityFields Fields, string Password);

internal interface IUserDirectoryStore
{
    Task<IEnumerable<PublicUser>> ListAsync(int actor, bool admin, int? id = null);
    Task<IReadOnlyList<PublicUser>> CreateStaffAsync(IEnumerable<NewStaff> inputs, int creator, bool admin);
    Task<PublicUser> UpdateStaffAsync(int id, IdentityFields fields);
    Task<PublicUser> ChangeStatusAsync(int id, string status, bool approve, int actor, Action<string> validateStatus);
}

internal sealed class UserDirectory(IUserDirectoryStore store)
{
    internal Task<IEnumerable<PublicUser>> ListAsync(int actor, bool admin, int? id = null) => store.ListAsync(actor, admin, id);

    internal Task<IReadOnlyList<PublicUser>> CreateStaffAsync(CreateUserInput[] inputs, int creator, bool admin)
    {
        if (inputs is null || inputs.Length is 0 or > 500)
            throw new ApplicationError(ApplicationErrorKind.Invalid, "Envía de 1 a 500 usuarios por carga.");
        return store.CreateStaffAsync(ValidateStaff(inputs), creator, admin);
    }

    private static IEnumerable<NewStaff> ValidateStaff(CreateUserInput[] inputs)
    {
        foreach (var input in inputs)
        {
            if (input is null) throw new ApplicationError(ApplicationErrorKind.Invalid, "Falta la información del usuario.");
            var fields = IdentityRules.Validate(new(input.Username, input.Role, input.Identification, input.Email));
            IdentityRules.Password(input.Password);
            yield return new(fields, input.Password);
        }
    }

    internal Task<PublicUser> UpdateStaffAsync(int id, EditUserInput input) =>
        store.UpdateStaffAsync(id, IdentityRules.Validate(new(input.Username, input.Role, input.Identification, input.Email)));

    internal Task<PublicUser> ChangeStatusAsync(int id, string status, bool approve, int actor) =>
        store.ChangeStatusAsync(id, status, approve, actor, previous => IdentityRules.ChangeStaffStatus(previous, status, approve));
}
