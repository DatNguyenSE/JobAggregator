using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAggregator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDailyProGroupUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UserFacebookGroups",
                columns: table => new
                {
                    AppUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    FacebookGroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    UsageDay = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserFacebookGroups", x => new { x.AppUserId, x.UsageDay, x.FacebookGroupId });
                    table.ForeignKey(
                        name: "FK_UserFacebookGroups_AppUsers_AppUserId",
                        column: x => x.AppUserId,
                        principalTable: "AppUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserFacebookGroups_FacebookGroups_FacebookGroupId",
                        column: x => x.FacebookGroupId,
                        principalTable: "FacebookGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "PlanPolicies",
                keyColumn: "Code",
                keyValue: "Pro",
                column: "ScrapingEnabled",
                value: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserFacebookGroups_FacebookGroupId",
                table: "UserFacebookGroups",
                column: "FacebookGroupId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserFacebookGroups");

            migrationBuilder.UpdateData(
                table: "PlanPolicies",
                keyColumn: "Code",
                keyValue: "Pro",
                column: "ScrapingEnabled",
                value: false);
        }
    }
}
