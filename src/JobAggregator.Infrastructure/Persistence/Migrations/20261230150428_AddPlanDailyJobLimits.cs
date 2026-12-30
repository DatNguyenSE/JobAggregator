using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobAggregator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlanDailyJobLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FacebookJobsPerDay",
                table: "PlanPolicies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Vieclam24hJobsPerDay",
                table: "PlanPolicies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.UpdateData(
                table: "PlanPolicies",
                keyColumn: "Code",
                keyValue: "Free",
                columns: new[] { "FacebookJobsPerDay", "Vieclam24hJobsPerDay" },
                values: new object[] { 0, 0 });

            migrationBuilder.UpdateData(
                table: "PlanPolicies",
                keyColumn: "Code",
                keyValue: "Pro",
                columns: new[] { "FacebookJobsPerDay", "Vieclam24hJobsPerDay" },
                values: new object[] { 100, 300 });

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlanPolicy_DailyJobs",
                table: "PlanPolicies",
                sql: "\"FacebookJobsPerDay\" BETWEEN 0 AND 10000 AND \"Vieclam24hJobsPerDay\" BETWEEN 0 AND 10000");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PlanPolicy_DailyJobs",
                table: "PlanPolicies");

            migrationBuilder.DropColumn(
                name: "FacebookJobsPerDay",
                table: "PlanPolicies");

            migrationBuilder.DropColumn(
                name: "Vieclam24hJobsPerDay",
                table: "PlanPolicies");
        }
    }
}
