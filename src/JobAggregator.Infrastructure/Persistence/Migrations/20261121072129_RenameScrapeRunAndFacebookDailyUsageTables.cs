using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAggregator.Infrastructure.Persistence.Migrations;

public partial class RenameScrapeRunAndFacebookDailyUsageTables : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        RenameScrapeRuns(migrationBuilder, "JobSearchRequests", "ScrapeRuns");
        RenameDailyUsage(migrationBuilder, "UserFacebookGroups", "FacebookGroupDailyUsages");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        RenameDailyUsage(migrationBuilder, "FacebookGroupDailyUsages", "UserFacebookGroups");
        RenameScrapeRuns(migrationBuilder, "ScrapeRuns", "JobSearchRequests");
    }

    private static void RenameScrapeRuns(MigrationBuilder migration, string oldName, string newName)
    {
        migration.RenameTable(name: oldName, newName: newName);
        RenameConstraint(migration, newName, $"PK_{oldName}", $"PK_{newName}");
        RenameConstraint(migration, newName,
            $"FK_{oldName}_FacebookGroups_FacebookGroupId", $"FK_{newName}_FacebookGroups_FacebookGroupId");

        foreach (var suffix in new[] { "FacebookGroupId", "OwnerId_CreatedAt", "OwnerId_IdempotencyKey", "ScopeKey_CreatedAt" })
        {
            migration.RenameIndex(name: $"IX_{oldName}_{suffix}", table: newName, newName: $"IX_{newName}_{suffix}");
        }
    }

    private static void RenameDailyUsage(MigrationBuilder migration, string oldName, string newName)
    {
        migration.RenameTable(name: oldName, newName: newName);
        RenameConstraint(migration, newName, $"PK_{oldName}", $"PK_{newName}");
        RenameConstraint(migration, newName, $"FK_{oldName}_AppUsers_AppUserId", $"FK_{newName}_AppUsers_AppUserId");
        RenameConstraint(migration, newName,
            $"FK_{oldName}_FacebookGroups_FacebookGroupId", $"FK_{newName}_FacebookGroups_FacebookGroupId");
        migration.RenameIndex(name: $"IX_{oldName}_FacebookGroupId", table: newName, newName: $"IX_{newName}_FacebookGroupId");
    }

    private static void RenameConstraint(MigrationBuilder migration, string table, string oldName, string newName)
    {
        migration.Sql($"""ALTER TABLE "{table}" RENAME CONSTRAINT "{oldName}" TO "{newName}";""");
    }
}
