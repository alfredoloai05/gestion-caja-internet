namespace Caja;

internal interface IRoleMenuStore
{
    Task<IEnumerable<MenuOption>> ListAsync();
    Task<MenuOption?> UpdateAsync(MenuOption option);
}

internal sealed class RoleMenu(IRoleMenuStore store)
{
    internal Task<IEnumerable<MenuOption>> ListAsync() => store.ListAsync();

    internal async Task<MenuOption> UpdateAsync(string role, UpdateMenuInput input)
    {
        var label = input.Label?.Trim() ?? "";
        var path = input.Path?.Trim() ?? "";
        if (role is not ("ADMIN" or "GESTOR" or "CAJERO" or "CLIENTE"))
            throw new ApplicationError(ApplicationErrorKind.Invalid, "Rol de menú inválido.");
        if (path.Length == 0 || label.Length is 0 or > 80 || input.Position < 1)
            throw new ApplicationError(ApplicationErrorKind.Invalid, "Ingresa una opción, un nombre de hasta 80 caracteres y una posición positiva.");
        if (role == "ADMIN" && path == "/menu" && !input.Active)
            throw new ApplicationError(ApplicationErrorKind.Conflict, "La administración del menú debe permanecer disponible.");

        return await store.UpdateAsync(new(role, path, label, input.Position, input.Active))
            ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Opción de menú no encontrada.");
    }
}
