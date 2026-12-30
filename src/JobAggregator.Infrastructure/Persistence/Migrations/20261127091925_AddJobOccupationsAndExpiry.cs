using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAggregator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJobOccupationsAndExpiry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiresAt",
                table: "JobPosts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ExpiryIsEstimated",
                table: "JobPosts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Industry",
                table: "JobPosts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "Occupations",
                table: "JobPosts",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.CreateTable(
                name: "CatalogSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    DefaultExpiryDays = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogSettings", x => x.Id);
                    table.CheckConstraint("CK_CatalogSettings_Limits", "\"DefaultExpiryDays\" BETWEEN 1 AND 365 AND \"Version\" > 0");
                    table.CheckConstraint("CK_CatalogSettings_Singleton", "\"Id\" = 1");
                });

            migrationBuilder.InsertData(
                table: "CatalogSettings",
                columns: new[] { "Id", "DefaultExpiryDays", "UpdatedAt", "Version" },
                values: new object[] { 1, 30, new DateTime(2026, 11, 27, 0, 0, 0, 0, DateTimeKind.Utc), 1 });

            migrationBuilder.CreateIndex(
                name: "IX_JobPosts_ExpiresAt",
                table: "JobPosts",
                column: "ExpiresAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CatalogSettings");

            migrationBuilder.DropIndex(
                name: "IX_JobPosts_ExpiresAt",
                table: "JobPosts");

            migrationBuilder.DropColumn(
                name: "ExpiresAt",
                table: "JobPosts");

            migrationBuilder.DropColumn(
                name: "ExpiryIsEstimated",
                table: "JobPosts");

            migrationBuilder.DropColumn(
                name: "Industry",
                table: "JobPosts");

            migrationBuilder.DropColumn(
                name: "Occupations",
                table: "JobPosts");
        }
    }
}
