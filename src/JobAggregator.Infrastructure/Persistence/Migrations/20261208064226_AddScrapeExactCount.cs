using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAggregator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddScrapeExactCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CatalogSettings_Limits",
                table: "CatalogSettings");

            migrationBuilder.AddColumn<string>(
                name: "ReadStatsJson",
                table: "ScrapeRuns",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StopReason",
                table: "ScrapeRuns",
                type: "varchar(30)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExperienceLevel",
                table: "JobPosts",
                type: "varchar(20)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SeniorityLevel",
                table: "JobPosts",
                type: "varchar(20)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxPostAgeDays",
                table: "CatalogSettings",
                type: "integer",
                nullable: false,
                defaultValue: 90);

            migrationBuilder.CreateTable(
                name: "NonJobVerdicts",
                columns: table => new
                {
                    Platform = table.Column<string>(type: "text", nullable: false),
                    ExternalId = table.Column<string>(type: "text", nullable: false),
                    ContentHash = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NonJobVerdicts", x => new { x.Platform, x.ExternalId, x.ContentHash });
                });

            migrationBuilder.UpdateData(
                table: "CatalogSettings",
                keyColumn: "Id",
                keyValue: 1,
                column: "MaxPostAgeDays",
                value: 90);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CatalogSettings_Limits",
                table: "CatalogSettings",
                sql: "\"DefaultExpiryDays\" BETWEEN 1 AND 365 AND \"MaxPostAgeDays\" BETWEEN 1 AND 365 AND \"Version\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_NonJobVerdicts_ExpiresAt",
                table: "NonJobVerdicts",
                column: "ExpiresAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NonJobVerdicts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CatalogSettings_Limits",
                table: "CatalogSettings");

            migrationBuilder.DropColumn(
                name: "ReadStatsJson",
                table: "ScrapeRuns");

            migrationBuilder.DropColumn(
                name: "StopReason",
                table: "ScrapeRuns");

            migrationBuilder.DropColumn(
                name: "ExperienceLevel",
                table: "JobPosts");

            migrationBuilder.DropColumn(
                name: "SeniorityLevel",
                table: "JobPosts");

            migrationBuilder.DropColumn(
                name: "MaxPostAgeDays",
                table: "CatalogSettings");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CatalogSettings_Limits",
                table: "CatalogSettings",
                sql: "\"DefaultExpiryDays\" BETWEEN 1 AND 365 AND \"Version\" > 0");
        }
    }
}
