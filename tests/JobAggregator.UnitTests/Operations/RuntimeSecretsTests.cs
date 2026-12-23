using System.Text.Json;
using JobAggregator.Presentation.Auth;
using JobAggregator.Presentation.Configuration;
using Npgsql;

namespace JobAggregator.UnitTests.Operations;

public class RuntimeSecretsTests
{
    private const string RdsSecret = """{"host":"db.internal","port":5432,"dbname":"jobaggregator","username":"jobagg_app","password":"p@ss;word"}""";

    private static Dictionary<string, string?> Load(Dictionary<string, string?> environment, Dictionary<string, string> secrets) =>
        RuntimeSecrets.Load(name => environment.GetValueOrDefault(name), id => secrets[id]);

    [Fact]
    public void Each_configured_secret_maps_to_its_configuration_keys()
    {
        var values = Load(
            new()
            {
                [RuntimeSecrets.DatabaseSecretVariable] = "db",
                [RuntimeSecrets.ApifySecretVariable] = "apify",
                [RuntimeSecrets.GmailSecretVariable] = "gmail",
                [RuntimeSecrets.OriginVerifySecretVariable] = "origin",
            },
            new()
            {
                ["db"] = RdsSecret,
                ["apify"] = """{"APIFY_API_KEY":"apify-token"}""",
                ["gmail"] = """{"client_id":"id","client_secret":"secret"}""",
                ["origin"] = """{"value":"header-value"}""",
            });

        Assert.Equal("apify-token", values["APIFY_API_KEY"]);
        Assert.Equal("id", values["Gmail:ClientId"]);
        Assert.Equal("secret", values["Gmail:ClientSecret"]);
        Assert.Equal("header-value", values[OriginVerification.ConfigurationKey]);
        Assert.StartsWith("Host=db.internal", values["DB_CONNECTION_STRING"]);
    }

    [Fact]
    public void Only_configured_secrets_are_read()
    {
        var read = new List<string>();

        var values = RuntimeSecrets.Load(
            name => name == RuntimeSecrets.ApifySecretVariable ? "apify" : null,
            id => { read.Add(id); return """{"APIFY_API_KEY":"k"}"""; });

        Assert.Equal(new[] { "apify" }, read);
        Assert.Equal(new[] { "APIFY_API_KEY" }, values.Keys);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Nothing_is_read_on_a_developer_machine(string? value) =>
        Assert.Empty(RuntimeSecrets.Load(_ => value, _ => throw new InvalidOperationException("must not call Secrets Manager")));

    [Fact]
    public void Rds_format_becomes_a_tls_connection_string_with_a_small_pool()
    {
        using var json = JsonDocument.Parse(RdsSecret);

        var connection = new NpgsqlConnectionStringBuilder(RuntimeSecrets.DatabaseConnectionString(json.RootElement));

        Assert.Equal("db.internal", connection.Host);
        Assert.Equal(5432, connection.Port);
        Assert.Equal("jobaggregator", connection.Database);
        Assert.Equal("jobagg_app", connection.Username);
        // Special characters in the password survive the builder's quoting.
        Assert.Equal("p@ss;word", connection.Password);
        Assert.Equal(SslMode.Require, connection.SslMode);
        Assert.Equal(5, connection.MaxPoolSize);
    }

    [Theory]
    [InlineData("""{"host":"h","port":"6543","dbname":"d","username":"u","password":"p"}""", 6543)]
    [InlineData("""{"host":"h","dbname":"d","username":"u","password":"p"}""", 5432)]
    public void Port_may_be_a_string_or_missing(string secret, int port)
    {
        using var json = JsonDocument.Parse(secret);

        Assert.Equal(port, new NpgsqlConnectionStringBuilder(RuntimeSecrets.DatabaseConnectionString(json.RootElement)).Port);
    }

    [Fact]
    public void A_legacy_secret_keeps_its_full_connection_string()
    {
        using var json = JsonDocument.Parse("""{"DB_CONNECTION_STRING":"Host=old;Database=x","host":"ignored"}""");

        Assert.Equal("Host=old;Database=x", RuntimeSecrets.DatabaseConnectionString(json.RootElement));
    }

    [Theory]
    [InlineData("""{"host":"h","dbname":"d","username":"u"}""", "password")]
    [InlineData("""{"host":"h","dbname":"d","username":"u","password":""}""", "password")]
    [InlineData("""{"dbname":"d","username":"u","password":"p"}""", "host")]
    [InlineData("""{"host":"h","dbname":5,"username":"u","password":"p"}""", "dbname")]
    public void Missing_or_invalid_fields_name_the_field(string secret, string field)
    {
        using var json = JsonDocument.Parse(secret);

        var error = Assert.Throws<InvalidOperationException>(() => RuntimeSecrets.DatabaseConnectionString(json.RootElement));
        Assert.Contains($"'{field}'", error.Message);
    }

    [Fact]
    public void A_secret_value_never_appears_in_the_error()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Load(
            new() { [RuntimeSecrets.ApifySecretVariable] = "apify" },
            new() { ["apify"] = """{"apify_api_key":"top-secret"}""" }));

        Assert.DoesNotContain("top-secret", error.Message);
    }
}
