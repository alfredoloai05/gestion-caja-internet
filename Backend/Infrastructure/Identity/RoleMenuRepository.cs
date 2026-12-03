using Dapper;
using Npgsql;

namespace Caja;

internal sealed class RoleMenuRepository(NpgsqlDataSource source) : IRoleMenuStore
{
    internal static async Task<IReadOnlyList<MenuEntry>> VisibleAsync(NpgsqlConnection db, string role, NpgsqlTransaction? tx = null)
    {
        var rows = await db.QueryAsync<MenuEntry>("""
            SELECT label,path FROM role_menu WHERE role=@role AND active ORDER BY position,path
            """, new { role }, tx);
        return rows.AsList();
    }

    public async Task<IEnumerable<MenuOption>> ListAsync()
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.QueryAsync<MenuOption>("""
            SELECT role,path,label,position,active FROM role_menu ORDER BY role,position,path
            """);
    }

    public async Task<MenuOption?> UpdateAsync(MenuOption option)
    {
        await using var db = await source.OpenConnectionAsync();
        return await db.QuerySingleOrDefaultAsync<MenuOption>("""
            UPDATE role_menu SET label=@label,position=@position,active=@active WHERE role=@role AND path=@path
            RETURNING role,path,label,position,active
            """, option);
    }

    internal async Task<HashSet<string>> ActivePathsAsync(string role, string[] paths, CancellationToken cancellationToken)
    {
        await using var db = await source.OpenConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<string>(new CommandDefinition("""
            SELECT path FROM role_menu WHERE role=@role AND active AND path=ANY(@paths)
            """, new { role, paths }, cancellationToken: cancellationToken));
        return rows.ToHashSet(StringComparer.Ordinal);
    }
}
