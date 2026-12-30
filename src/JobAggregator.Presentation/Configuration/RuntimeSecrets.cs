using System.Text.Json;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using JobAggregator.Infrastructure.Networking;
using JobAggregator.Presentation.Auth;
using Npgsql;

namespace JobAggregator.Presentation.Configuration;

/// <summary>
/// Reads secrets from AWS Secrets Manager once, when the function starts, and exposes them as configuration keys.
/// Each environment variable below holds a secret ARN or name, so secret values never appear in the function
/// configuration. A variable that is not set loads nothing: on a developer machine appsettings and user-secrets apply.
/// A changed secret is picked up by new function instances (or right away after a redeploy).
/// </summary>
public static class RuntimeSecrets
{
    public const string DatabaseSecretVariable = "DB_SECRET_ARN";
    public const string ApifySecretVariable = "APIFY_SECRET_ARN";
    public const string GmailSecretVariable = "GMAIL_SECRET_ARN";
    public const string OriginVerifySecretVariable = "ORIGIN_VERIFY_SECRET_ARN";

    /// <summary>
    /// Secret with the headers every OTLP request must carry, in the form of OTEL_EXPORTER_OTLP_HEADERS
    /// (for Grafana Cloud: <c>Authorization=Basic%20&lt;base64 of instance id:token&gt;</c>).
    /// </summary>
    public const string OtlpSecretVariable = "OTLP_SECRET_ARN";

    public static IConfigurationBuilder AddRuntimeSecrets(this IConfigurationBuilder builder)
    {
        var values = Load(Environment.GetEnvironmentVariable, ReadFromSecretsManager);
        if (values.Count > 0) builder.AddInMemoryCollection(values);
        return builder;
    }

    /// <summary>Maps each configured secret to configuration keys. <paramref name="read"/> returns the secret JSON.</summary>
    public static Dictionary<string, string?> Load(Func<string, string?> environment, Func<string, string> read)
    {
        var values = new Dictionary<string, string?>();
        void From(string variable, Action<JsonElement> map)
        {
            var secretId = environment(variable);
            if (string.IsNullOrWhiteSpace(secretId)) return;
            using var document = JsonDocument.Parse(read(secretId));
            map(document.RootElement);
        }
        From(DatabaseSecretVariable, json => values["DB_CONNECTION_STRING"] = DatabaseConnectionString(json));
        From(ApifySecretVariable, json => values["APIFY_API_KEY"] = Required(json, "APIFY_API_KEY"));
        From(GmailSecretVariable, json =>
        {
            values["Gmail:ClientId"] = Required(json, "client_id");
            values["Gmail:ClientSecret"] = Required(json, "client_secret");
        });
        From(OriginVerifySecretVariable, json => values[OriginVerification.ConfigurationKey] = Required(json, "value"));
        // The OpenTelemetry exporter reads this key from configuration (Telemetry/TelemetrySetup.cs).
        From(OtlpSecretVariable, json => values["OTEL_EXPORTER_OTLP_HEADERS"] = Required(json, "headers"));
        return values;
    }

    /// <summary>
    /// A legacy secret that holds a full DB_CONNECTION_STRING, or the RDS format (host, port, dbname, username, password).
    /// </summary>
    public static string DatabaseConnectionString(JsonElement json)
    {
        if (json.TryGetProperty("DB_CONNECTION_STRING", out var legacy) && legacy.GetString() is { Length: > 0 } text)
            return text;
        return new NpgsqlConnectionStringBuilder
        {
            Host = Required(json, "host"),
            Port = json.TryGetProperty("port", out var port)
                ? port.ValueKind == JsonValueKind.Number ? port.GetInt32() : int.Parse(port.GetString()!)
                : 5432,
            Database = Required(json, "dbname"),
            Username = Required(json, "username"),
            Password = Required(json, "password"),
            // RDS accepts TLS; the traffic stays inside the VPC, so the server certificate is not pinned.
            SslMode = SslMode.Require,
            // A Lambda instance serves one request at a time: a small pool keeps the RDS connection count bounded.
            MaxPoolSize = 5,
        }.ConnectionString;
    }

    public static string Required(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : throw new InvalidOperationException($"The secret has no '{name}' value.");

    public static string ReadFromSecretsManager(string secretId)
    {
        using var client = new AmazonSecretsManagerClient(Ipv6Egress.Apply(new AmazonSecretsManagerConfig()));
        // Configuration is built before the host starts, so this runs synchronously once per cold start.
        return client.GetSecretValueAsync(new GetSecretValueRequest { SecretId = secretId }).GetAwaiter().GetResult().SecretString;
    }
}
