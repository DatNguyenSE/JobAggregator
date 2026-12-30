using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAggregator.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Search profiles become unique (ignoring case) and no longer delete their jobs; scrape runs drop the unused
    /// ScopeKey, check their status, record what they cost, and get a small index of the runs in progress.
    /// </summary>
    public partial class TightenScrapeRunsAndSearchProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_JobPosts_SearchKeywords_SearchKeywordId",
                table: "JobPosts");

            // Profiles that differ only in case were created by workers racing each other. Keep the most recently
            // used one of each, move the jobs of the others to it, then let a unique index stop new duplicates.
            migrationBuilder.Sql("""
                CREATE TEMP TABLE keyword_keep ON COMMIT DROP AS
                SELECT "Id", first_value("Id") OVER (
                    PARTITION BY lower("Keyword"), lower("Location"), lower("JobType")
                    ORDER BY "LastScrapedAt" DESC, "Id") AS "Keep"
                FROM "SearchKeywords";
                UPDATE "JobPosts" AS j SET "SearchKeywordId" = k."Keep"
                FROM keyword_keep AS k WHERE j."SearchKeywordId" = k."Id" AND k."Id" <> k."Keep";
                DELETE FROM "SearchKeywords" AS s
                USING keyword_keep AS k WHERE s."Id" = k."Id" AND k."Id" <> k."Keep";
                CREATE UNIQUE INDEX "IX_SearchKeywords_Lower"
                    ON "SearchKeywords" (lower("Keyword"), lower("Location"), lower("JobType"));
                """);

            migrationBuilder.DropIndex(
                name: "IX_ScrapeRuns_ScopeKey_CreatedAt",
                table: "ScrapeRuns");

            migrationBuilder.DropColumn(
                name: "ScopeKey",
                table: "ScrapeRuns");

            migrationBuilder.AddColumn<decimal>(
                name: "ApifyCostUsd",
                table: "ScrapeRuns",
                type: "numeric(10,4)",
                precision: 10,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ModelInputTokens",
                table: "ScrapeRuns",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ModelOutputTokens",
                table: "ScrapeRuns",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_ScrapeRuns_Active",
                table: "ScrapeRuns",
                columns: new[] { "Status", "OwnerId" },
                filter: "\"Status\" IN ('pending', 'scraping', 'processing')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ScrapeRuns_Cost",
                table: "ScrapeRuns",
                sql: "(\"ApifyCostUsd\" IS NULL OR \"ApifyCostUsd\" >= 0) AND \"ModelInputTokens\" >= 0 AND \"ModelOutputTokens\" >= 0");

            // NOT VALID: checked for every new or changed row, without failing the deploy on an old row nobody touches.
            migrationBuilder.Sql("""
                ALTER TABLE "ScrapeRuns" ADD CONSTRAINT "CK_ScrapeRuns_Status"
                CHECK ("Status" IN ('pending', 'scraping', 'processing', 'complete', 'partial', 'failed')) NOT VALID;
                """);

            migrationBuilder.AddForeignKey(
                name: "FK_JobPosts_SearchKeywords_SearchKeywordId",
                table: "JobPosts",
                column: "SearchKeywordId",
                principalTable: "SearchKeywords",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_JobPosts_SearchKeywords_SearchKeywordId",
                table: "JobPosts");

            migrationBuilder.Sql("""DROP INDEX "IX_SearchKeywords_Lower";""");

            migrationBuilder.DropIndex(
                name: "IX_ScrapeRuns_Active",
                table: "ScrapeRuns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ScrapeRuns_Cost",
                table: "ScrapeRuns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ScrapeRuns_Status",
                table: "ScrapeRuns");

            migrationBuilder.DropColumn(
                name: "ApifyCostUsd",
                table: "ScrapeRuns");

            migrationBuilder.DropColumn(
                name: "ModelInputTokens",
                table: "ScrapeRuns");

            migrationBuilder.DropColumn(
                name: "ModelOutputTokens",
                table: "ScrapeRuns");

            migrationBuilder.AddColumn<string>(
                name: "ScopeKey",
                table: "ScrapeRuns",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_ScrapeRuns_ScopeKey_CreatedAt",
                table: "ScrapeRuns",
                columns: new[] { "ScopeKey", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_JobPosts_SearchKeywords_SearchKeywordId",
                table: "JobPosts",
                column: "SearchKeywordId",
                principalTable: "SearchKeywords",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
