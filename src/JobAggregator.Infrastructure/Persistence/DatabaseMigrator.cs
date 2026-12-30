using System.Text.RegularExpressions;
using JobAggregator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace JobAggregator.Infrastructure.Persistence;

/// <summary>
/// Applies EF Core migrations with the database owner (master) credentials and keeps the application login in step:
/// the application role exists, has the current password and may read and write data, but cannot change the schema.
/// Run by the migration function after each deploy, and safe to run again (every step is idempotent).
/// </summary>
public static partial class DatabaseMigrator
{
    public sealed record Result(IReadOnlyList<string> Applied, IReadOnlyList<string> Pending);

    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$")]
    private static partial Regex RoleName();

    public static async Task<Result> RunAsync(string ownerConnectionString, string appUser, string appPassword,
        CancellationToken cancellationToken = default)
    {
        // Role names cannot be bound as parameters in DDL, so only plain lowercase identifiers are accepted.
        if (!RoleName().IsMatch(appUser)) throw new ArgumentException("The application user must be a lowercase identifier.", nameof(appUser));
        if (string.IsNullOrEmpty(appPassword)) throw new ArgumentException("The application password is empty.", nameof(appPassword));
        var database = new NpgsqlConnectionStringBuilder(ownerConnectionString).Database
            ?? throw new ArgumentException("The connection string has no database.", nameof(ownerConnectionString));

        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ownerConnectionString).Options;
        await using var db = new AppDbContext(options);
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        await db.Database.MigrateAsync(cancellationToken);

        await using var connection = new NpgsqlConnection(ownerConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using (var exists = new NpgsqlCommand("SELECT 1 FROM pg_roles WHERE rolname = @name", connection))
        {
            exists.Parameters.AddWithValue("name", appUser);
            var create = await exists.ExecuteScalarAsync(cancellationToken) is null;
            var password = appPassword.Replace("'", "''");
            await ExecuteAsync(connection, create
                ? $"CREATE ROLE \"{appUser}\" LOGIN PASSWORD '{password}'"
                : $"ALTER ROLE \"{appUser}\" WITH LOGIN PASSWORD '{password}'", cancellationToken);
        }
        foreach (var grant in new[]
        {
            $"GRANT CONNECT ON DATABASE \"{database.Replace("\"", "\"\"")}\" TO \"{appUser}\"",
            $"GRANT USAGE ON SCHEMA public TO \"{appUser}\"",
            $"GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO \"{appUser}\"",
            $"GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA public TO \"{appUser}\"",
            // Tables created by later migrations (owned by the same owner) get the same rights.
            $"ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO \"{appUser}\"",
            $"ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT, UPDATE ON SEQUENCES TO \"{appUser}\"",
            // PostgreSQL 15+ already denies CREATE on public to other roles; older servers allowed it.
            "REVOKE CREATE ON SCHEMA public FROM PUBLIC",
        })
        {
            await ExecuteAsync(connection, grant, cancellationToken);
        }
        var stillPending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        return new Result(pending.Except(stillPending).ToList(), stillPending);
    }

    /// <summary>Migrations not yet applied, without changing anything (the pipeline snapshots RDS only when there are some).</summary>
    public static async Task<IReadOnlyList<string>> PendingAsync(string ownerConnectionString, CancellationToken cancellationToken = default)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ownerConnectionString).Options;
        await using var db = new AppDbContext(options);
        return (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
