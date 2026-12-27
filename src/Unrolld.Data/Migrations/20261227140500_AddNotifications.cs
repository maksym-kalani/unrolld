using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class AddNotifications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Notifications",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                RecipientId = table.Column<string>(type: "text", nullable: false),
                Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                Kind = table.Column<string>(type: "character varying(26)", maxLength: 26, nullable: false),
                ActorUserId = table.Column<string>(type: "text", nullable: true),
                ParticipantUserId = table.Column<string>(type: "text", nullable: true),
                PreviousMasterUserId = table.Column<string>(type: "text", nullable: true),
                NewMasterUserId = table.Column<string>(type: "text", nullable: true),
                CampaignId = table.Column<Guid>(type: "uuid", nullable: true),
                InvitationId = table.Column<Guid>(type: "uuid", nullable: true),
                SessionId = table.Column<Guid>(type: "uuid", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                SeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Notifications", x => x.Id);
                table.ForeignKey(
                    name: "FK_Notifications_AspNetUsers_RecipientId",
                    column: x => x.RecipientId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Notifications_RecipientId",
            table: "Notifications",
            column: "RecipientId",
            filter: "\"SeenAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Notifications_RecipientId_CreatedAt_Id",
            table: "Notifications",
            columns: ["RecipientId", "CreatedAt", "Id"],
            descending: [false, true, false]);

        migrationBuilder.CreateIndex(
            name: "IX_Notifications_SeenAt",
            table: "Notifications",
            column: "SeenAt",
            filter: "\"SeenAt\" IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Notifications");
    }
}
