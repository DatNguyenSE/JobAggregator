using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAggregator.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Source names become lower case in every table that stores one, and a check constraint keeps them so.
    /// Vieclam24h jobs used to be stored as "ViecLam24h", so every query had to compare lower("Platform") and could
    /// not use the indexes on the column.
    /// </summary>
    public partial class NormalizePlatformNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A job stored twice under names that differ only by case would break the unique index on
            // (Platform, ExternalId) once both are lower case. The row scraped last is kept; the links, marks and
            // sent applications of the other row move to it. Nothing an account owns is lost.
            migrationBuilder.Sql("""
                CREATE TEMPORARY TABLE "_PlatformCaseDuplicates" AS
                SELECT ranked."Id" AS "DropId", ranked."KeepId"
                FROM (
                    SELECT "Id", first_value("Id") OVER (
                        PARTITION BY lower("Platform"), "ExternalId"
                        ORDER BY COALESCE("LastScrapedAt", "CreatedAt") DESC, "Id") AS "KeepId"
                    FROM "JobPosts") AS ranked
                WHERE ranked."Id" <> ranked."KeepId";

                UPDATE "UserScrapedJobs" AS link SET "JobPostId" = moved."KeepId"
                FROM (
                    SELECT DISTINCT ON (l."AppUserId", d."KeepId") l."AppUserId", l."JobPostId" AS "DropId", d."KeepId"
                    FROM "UserScrapedJobs" AS l
                    JOIN "_PlatformCaseDuplicates" AS d ON d."DropId" = l."JobPostId"
                    WHERE NOT EXISTS (
                        SELECT 1 FROM "UserScrapedJobs" AS kept
                        WHERE kept."AppUserId" = l."AppUserId" AND kept."JobPostId" = d."KeepId")
                    ORDER BY l."AppUserId", d."KeepId", l."LastSeenAt" DESC) AS moved
                WHERE link."AppUserId" = moved."AppUserId" AND link."JobPostId" = moved."DropId";

                UPDATE "UserJobStatuses" AS mark SET "JobPostId" = moved."KeepId"
                FROM (
                    SELECT DISTINCT ON (m."AppUserId", d."KeepId") m."AppUserId", m."JobPostId" AS "DropId", d."KeepId"
                    FROM "UserJobStatuses" AS m
                    JOIN "_PlatformCaseDuplicates" AS d ON d."DropId" = m."JobPostId"
                    WHERE NOT EXISTS (
                        SELECT 1 FROM "UserJobStatuses" AS kept
                        WHERE kept."AppUserId" = m."AppUserId" AND kept."JobPostId" = d."KeepId")
                    ORDER BY m."AppUserId", d."KeepId", m."UpdatedAt" DESC) AS moved
                WHERE mark."AppUserId" = moved."AppUserId" AND mark."JobPostId" = moved."DropId";

                UPDATE "ApplicationEmails" AS email SET "JobPostId" = d."KeepId"
                FROM "_PlatformCaseDuplicates" AS d
                WHERE email."JobPostId" = d."DropId";

                -- Deleting the other row also removes its locations and the links and marks that had a twin on the kept row.
                DELETE FROM "JobPosts" AS job USING "_PlatformCaseDuplicates" AS d WHERE job."Id" = d."DropId";
                DROP TABLE "_PlatformCaseDuplicates";

                UPDATE "JobPosts" SET "Platform" = lower("Platform") WHERE "Platform" <> lower("Platform");

                -- Verdicts are a cache of "this post is not a job": of two that differ only by case, one is enough.
                DELETE FROM "NonJobVerdicts" AS verdict
                USING (
                    SELECT ctid AS row_id, row_number() OVER (
                        PARTITION BY lower("Platform"), "ExternalId", "ContentHash"
                        ORDER BY "ExpiresAt" DESC) AS position
                    FROM "NonJobVerdicts") AS ranked
                WHERE verdict.ctid = ranked.row_id AND ranked.position > 1;
                UPDATE "NonJobVerdicts" SET "Platform" = lower("Platform") WHERE "Platform" <> lower("Platform");

                UPDATE "ScrapeRuns" SET "Platform" = lower("Platform") WHERE "Platform" <> lower("Platform");
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ScrapeRuns_Platform_Lowercase",
                table: "ScrapeRuns",
                sql: "\"Platform\" = lower(\"Platform\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NonJobVerdicts_Platform_Lowercase",
                table: "NonJobVerdicts",
                sql: "\"Platform\" = lower(\"Platform\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_JobPosts_Platform_Lowercase",
                table: "JobPosts",
                sql: "\"Platform\" = lower(\"Platform\")");
        }

        /// <summary>
        /// Only the constraints are removed. The names stay lower case: the code before this migration compared
        /// lower("Platform"), so it reads them correctly, and the original spelling of each row is not recorded.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ScrapeRuns_Platform_Lowercase",
                table: "ScrapeRuns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_NonJobVerdicts_Platform_Lowercase",
                table: "NonJobVerdicts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_JobPosts_Platform_Lowercase",
                table: "JobPosts");
        }
    }
}
