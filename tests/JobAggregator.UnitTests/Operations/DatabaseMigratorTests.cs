using JobAggregator.Infrastructure.Persistence;

namespace JobAggregator.UnitTests.Operations;

/// <summary>
/// Input checks of the migrator. They run before any connection is opened, so no database is needed; the migration
/// itself is covered by the --migrator check against PostgreSQL.
/// </summary>
public class DatabaseMigratorTests
{
    private const string Connection = "Host=127.0.0.1;Port=1;Database=jobaggregator;Username=owner;Password=x;Timeout=1";

    [Theory]
    [InlineData("Robert'); DROP TABLE \"JobPosts\";--")]
    [InlineData("JobAgg")]
    [InlineData("1app")]
    [InlineData("app-user")]
    [InlineData("app user")]
    [InlineData("")]
    public async Task Role_names_that_are_not_plain_identifiers_are_rejected(string appUser)
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() => DatabaseMigrator.RunAsync(Connection, appUser, "password"));
        Assert.Equal("appUser", error.ParamName);
    }

    [Fact]
    public async Task An_empty_password_is_rejected()
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() => DatabaseMigrator.RunAsync(Connection, "jobagg_app", ""));
        Assert.Equal("appPassword", error.ParamName);
    }

    [Fact]
    public async Task A_connection_string_without_a_database_is_rejected()
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() =>
            DatabaseMigrator.RunAsync("Host=127.0.0.1;Username=owner;Password=x", "jobagg_app", "password"));
        Assert.Equal("ownerConnectionString", error.ParamName);
    }
}
