using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace JobAggregator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionsPoliciesAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AdminAudits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorSub = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Action = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Target = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    BeforeJson = table.Column<string>(type: "text", nullable: false),
                    AfterJson = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdminAudits", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlanPolicies",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FacebookGroupLimit = table.Column<int>(type: "integer", nullable: false),
                    PostsPerRun = table.Column<int>(type: "integer", nullable: false),
                    ScrapingEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanPolicies", x => x.Code);
                    table.CheckConstraint("CK_PlanPolicy_Code", "\"Code\" IN ('Free','Pro')");
                    table.CheckConstraint("CK_PlanPolicy_Limits", "\"FacebookGroupLimit\" BETWEEN 0 AND 1000 AND \"PostsPerRun\" BETWEEN 0 AND 500 AND \"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "UserSubscriptions",
                columns: table => new
                {
                    AppUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserSubscriptions", x => x.AppUserId);
                    table.CheckConstraint("CK_Subscription_Expiry", "\"PlanCode\" <> 'Pro' OR \"ExpiresAt\" IS NOT NULL");
                    table.CheckConstraint("CK_Subscription_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_UserSubscriptions_AppUsers_AppUserId",
                        column: x => x.AppUserId,
                        principalTable: "AppUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserSubscriptions_PlanPolicies_PlanCode",
                        column: x => x.PlanCode,
                        principalTable: "PlanPolicies",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "PlanPolicies",
                columns: new[] { "Code", "FacebookGroupLimit", "PostsPerRun", "ScrapingEnabled", "Version" },
                values: new object[,]
                {
                    { "Free", 0, 0, false, 1 },
                    { "Pro", 4, 20, false, 1 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdminAudits_CreatedAt",
                table: "AdminAudits",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_UserSubscriptions_PlanCode",
                table: "UserSubscriptions",
                column: "PlanCode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdminAudits");

            migrationBuilder.DropTable(
                name: "UserSubscriptions");

            migrationBuilder.DropTable(
                name: "PlanPolicies");
        }
    }
}
