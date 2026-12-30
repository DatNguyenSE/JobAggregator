using System.Text.Json;
using Amazon.Lambda.Core;
using JobAggregator.Infrastructure.Persistence;
using JobAggregator.Presentation.Configuration;
using Npgsql;

namespace JobAggregator.Presentation;

/// <summary>Input of the migration function. CheckOnly lists pending migrations without applying them.</summary>
public sealed record MigrationRequest(bool CheckOnly = false);

/// <summary>
/// Runs inside the VPC after each deploy (the pipeline invokes it): applies pending EF Core migrations with the
/// database owner, then keeps the application login (DB_SECRET_ARN) in step with its secret and grants.
/// </summary>
public class MigrationFunctions
{
    public async Task<string> MigrateHandler(MigrationRequest? request, ILambdaContext context)
    {
        var ownerSecretId = Environment.GetEnvironmentVariable("DB_OWNER_SECRET_ARN")
            ?? throw new InvalidOperationException("DB_OWNER_SECRET_ARN is not set.");
        var appSecretId = Environment.GetEnvironmentVariable(RuntimeSecrets.DatabaseSecretVariable)
            ?? throw new InvalidOperationException($"{RuntimeSecrets.DatabaseSecretVariable} is not set.");

        using var app = JsonDocument.Parse(RuntimeSecrets.ReadFromSecretsManager(appSecretId));
        using var owner = JsonDocument.Parse(RuntimeSecrets.ReadFromSecretsManager(ownerSecretId));
        // The RDS-managed owner secret holds only username and password; host and database come from the app secret.
        var ownerConnection = new NpgsqlConnectionStringBuilder(RuntimeSecrets.DatabaseConnectionString(app.RootElement))
        {
            Username = RuntimeSecrets.Required(owner.RootElement, "username"),
            Password = RuntimeSecrets.Required(owner.RootElement, "password"),
            Pooling = false,
        }.ConnectionString;

        if (request?.CheckOnly == true)
        {
            var pending = await DatabaseMigrator.PendingAsync(ownerConnection);
            context.Logger.LogInformation("Pending migrations: {Pending}", pending.Count);
            return JsonSerializer.Serialize(new { Pending = pending });
        }

        var result = await DatabaseMigrator.RunAsync(ownerConnection,
            RuntimeSecrets.Required(app.RootElement, "username"), RuntimeSecrets.Required(app.RootElement, "password"));
        context.Logger.LogInformation("Migrations applied: {Applied}. Still pending: {Pending}.",
            result.Applied.Count, result.Pending.Count);
        foreach (var name in result.Applied) context.Logger.LogInformation("Applied migration {Migration}", name);
        return JsonSerializer.Serialize(result);
    }
}
