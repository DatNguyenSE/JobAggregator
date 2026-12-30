using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAggregator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserScrapedJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UserScrapedJobs",
                columns: table => new
                {
                    AppUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    JobPostId = table.Column<Guid>(type: "uuid", nullable: false),
                    FirstScrapeRunId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastScrapeRunId = table.Column<Guid>(type: "uuid", nullable: false),
                    FirstSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserScrapedJobs", x => new { x.AppUserId, x.JobPostId });
                    table.ForeignKey(
                        name: "FK_UserScrapedJobs_AppUsers_AppUserId",
                        column: x => x.AppUserId,
                        principalTable: "AppUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserScrapedJobs_JobPosts_JobPostId",
                        column: x => x.JobPostId,
                        principalTable: "JobPosts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserScrapedJobs_ScrapeRuns_FirstScrapeRunId",
                        column: x => x.FirstScrapeRunId,
                        principalTable: "ScrapeRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserScrapedJobs_ScrapeRuns_LastScrapeRunId",
                        column: x => x.LastScrapeRunId,
                        principalTable: "ScrapeRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserScrapedJobs_AppUserId_LastSeenAt_JobPostId",
                table: "UserScrapedJobs",
                columns: new[] { "AppUserId", "LastSeenAt", "JobPostId" });

            migrationBuilder.CreateIndex(
                name: "IX_UserScrapedJobs_FirstScrapeRunId",
                table: "UserScrapedJobs",
                column: "FirstScrapeRunId");

            migrationBuilder.CreateIndex(
                name: "IX_UserScrapedJobs_JobPostId",
                table: "UserScrapedJobs",
                column: "JobPostId");

            migrationBuilder.CreateIndex(
                name: "IX_UserScrapedJobs_LastScrapeRunId",
                table: "UserScrapedJobs",
                column: "LastScrapeRunId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserScrapedJobs");
        }
    }
}
