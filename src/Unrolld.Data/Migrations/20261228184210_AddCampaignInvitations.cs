using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class AddCampaignInvitations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CampaignInvitations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CampaignId = table.Column<Guid>(type: "uuid", nullable: false),
                SenderUserId = table.Column<string>(type: "text", nullable: false),
                RecipientUserId = table.Column<string>(type: "text", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Decision = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignInvitations", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignInvitations_AspNetUsers_RecipientUserId",
                    column: x => x.RecipientUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignInvitations_AspNetUsers_SenderUserId",
                    column: x => x.SenderUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignInvitations_Campaigns_CampaignId",
                    column: x => x.CampaignId,
                    principalTable: "Campaigns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CampaignInvitations_Pending",
            table: "CampaignInvitations",
            columns: ["CampaignId", "RecipientUserId"],
            unique: true,
            filter: "\"Decision\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignInvitations_RecipientUserId_CreatedAt_Id",
            table: "CampaignInvitations",
            columns: ["RecipientUserId", "CreatedAt", "Id"],
            descending: [false, true, false],
            filter: "\"Decision\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignInvitations_SenderUserId",
            table: "CampaignInvitations",
            column: "SenderUserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CampaignInvitations");
    }
}
