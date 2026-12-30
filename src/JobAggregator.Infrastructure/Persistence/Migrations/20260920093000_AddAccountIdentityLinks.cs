using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace JobAggregator.Infrastructure.Persistence.Migrations;

public partial class AddAccountIdentityLinks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AccountIdentities",
            columns: table => new {
                CognitoSub = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                AppUserId = table.Column<Guid>(type: "uuid", nullable: false),
                Provider = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => {
                table.PrimaryKey("PK_AccountIdentities", x => x.CognitoSub);
                table.ForeignKey("FK_AccountIdentities_AppUsers_AppUserId", x => x.AppUserId, "AppUsers", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_AccountIdentity_Provider", "\"Provider\" = 'Google'");
            });
        migrationBuilder.CreateIndex("IX_AccountIdentities_AppUserId_Provider", "AccountIdentities", new[] { "AppUserId", "Provider" }, unique: true);
        migrationBuilder.CreateTable(
            name: "AccountLinkRequests",
            columns: table => new {
                TicketHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                AppUserId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CompletedBySub = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
            },
            constraints: table => {
                table.PrimaryKey("PK_AccountLinkRequests", x => x.TicketHash);
                table.ForeignKey("FK_AccountLinkRequests_AppUsers_AppUserId", x => x.AppUserId, "AppUsers", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_AccountLinkRequest_Expiry", "\"ExpiresAt\" > \"CreatedAt\"");
            });
        migrationBuilder.CreateIndex("IX_AccountLinkRequests_AppUserId", "AccountLinkRequests", "AppUserId");
        migrationBuilder.CreateIndex("IX_AccountLinkRequests_ExpiresAt", "AccountLinkRequests", "ExpiresAt");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("AccountLinkRequests");
        migrationBuilder.DropTable("AccountIdentities");
    }
}
