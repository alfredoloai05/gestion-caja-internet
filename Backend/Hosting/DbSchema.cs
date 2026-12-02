using System.Security.Cryptography;
using System.Text;
using Dapper;
using Npgsql;

namespace Caja;

public static class DbSchema
{
    public static async Task ApplyAsync(NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await db.ExecuteAsync("SELECT pg_advisory_xact_lock(7405801)", transaction: tx);
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS schema_history (
                name text PRIMARY KEY, checksum text NOT NULL, applied_at timestamptz NOT NULL DEFAULT now()
            )
            """, transaction: tx);

        var assembly = typeof(DbSchema).Assembly;
        var scripts = assembly.GetManifestResourceNames()
            .Where(name => name.Contains(".Database.") && name.EndsWith(".sql"))
            .Order(StringComparer.Ordinal);
        foreach (var name in scripts)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            var sql = (await reader.ReadToEndAsync()).ReplaceLineEndings("\n");
            var checksum = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
            var previous = await db.QuerySingleOrDefaultAsync<string>(
                "SELECT checksum FROM schema_history WHERE name=@name", new { name }, tx);
            if (previous == checksum) continue;
            if (previous is not null)
                throw new InvalidOperationException($"El script aplicado {name} cambió. Añade una migración nueva.");
            await db.ExecuteAsync(sql, transaction: tx);
            await db.ExecuteAsync("INSERT INTO schema_history(name,checksum) VALUES (@name,@checksum)",
                new { name, checksum }, tx);
        }
        await tx.CommitAsync();
    }
}
