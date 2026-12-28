using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DocQa.Infrastructure.Data;

/// <summary>Run by "DocQa.Worker migrate", before the app and the worker start.</summary>
public static class DatabaseSetup
{
    /// <summary>
    /// Updates the tables with the admin account. If the app uses a different account, creates it and lets it read
    /// and write rows only: it can't change tables, read server files or become an administrator.
    /// </summary>
    public static async Task RunAsync(string adminConnection, string appConnection, CancellationToken ct = default)
    {
        await using var db = new DocQaDbContext(new DbContextOptionsBuilder<DocQaDbContext>()
            .UseNpgsql(adminConnection, npgsql => npgsql.UseVector())
            .Options);
        await db.Database.MigrateAsync(ct);

        var app = new NpgsqlConnectionStringBuilder(appConnection);
        if (app.Username == new NpgsqlConnectionStringBuilder(adminConnection).Username)
            return;

        await using var connection = new NpgsqlConnection(adminConnection);
        await connection.OpenAsync(ct);

        // These statements can't take parameters, so PostgreSQL's own format() does the quoting.
        await using var build = new NpgsqlCommand("""
            SELECT format(
                CASE WHEN EXISTS (SELECT FROM pg_roles WHERE rolname = @name) THEN 'ALTER' ELSE 'CREATE' END
                || ' ROLE %1$I LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD %2$L;
                GRANT USAGE ON SCHEMA public TO %1$I;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO %1$I;
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO %1$I;
                REVOKE INSERT, UPDATE, DELETE ON "__EFMigrationsHistory" FROM %1$I;
                REVOKE UPDATE, DELETE ON audit_entries FROM %1$I;', @name, @password)
            """, connection);
        build.Parameters.AddWithValue("name", app.Username!);
        build.Parameters.AddWithValue("password", app.Password!);
        var sql = (string)(await build.ExecuteScalarAsync(ct))!;

        await using var run = new NpgsqlCommand(sql, connection);
        await run.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Stops the app early, with a clear message, when "migrate" was forgotten.</summary>
    public static async Task RequireUpToDateAsync(this IDbContextFactory<DocQaDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();
        if ((await db.Database.GetPendingMigrationsAsync()).Any())
            throw new InvalidOperationException("The database is out of date. Run: dotnet run --project src/DocQa.Worker -- migrate");
    }
}
