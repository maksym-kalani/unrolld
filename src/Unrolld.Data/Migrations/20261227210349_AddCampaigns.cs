using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class AddCampaigns : Migration
{
    private static readonly string[] CampaignParticipantKeyColumns = ["CampaignId", "UserId"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Campaigns",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                GameId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatorUserId = table.Column<string>(type: "text", nullable: false),
                IsOneshot = table.Column<bool>(type: "boolean", nullable: false),
                Status = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Campaigns", x => x.Id);
                table.ForeignKey(
                    name: "FK_Campaigns_AspNetUsers_CreatorUserId",
                    column: x => x.CreatorUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Campaigns_Games_GameId",
                    column: x => x.GameId,
                    principalTable: "Games",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CampaignCompletions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CampaignId = table.Column<Guid>(type: "uuid", nullable: false),
                ActorUserId = table.Column<string>(type: "text", nullable: false),
                CompletedOn = table.Column<DateOnly>(type: "date", nullable: false),
                RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignCompletions", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignCompletions_AspNetUsers_ActorUserId",
                    column: x => x.ActorUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignCompletions_Campaigns_CampaignId",
                    column: x => x.CampaignId,
                    principalTable: "Campaigns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CampaignParticipants",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CampaignId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignParticipants", x => x.Id);
                table.UniqueConstraint("AK_CampaignParticipants_CampaignId_UserId", x => new { x.CampaignId, x.UserId });
                table.ForeignKey(
                    name: "FK_CampaignParticipants_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignParticipants_Campaigns_CampaignId",
                    column: x => x.CampaignId,
                    principalTable: "Campaigns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CampaignMasterAssignments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CampaignId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<string>(type: "text", nullable: false),
                StartedOn = table.Column<DateOnly>(type: "date", nullable: false),
                StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignMasterAssignments", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignMasterAssignments_CampaignParticipants_CampaignId_U~",
                    columns: x => new { x.CampaignId, x.UserId },
                    principalTable: "CampaignParticipants",
                    principalColumns: CampaignParticipantKeyColumns,
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_CampaignMasterAssignments_Campaigns_CampaignId",
                    column: x => x.CampaignId,
                    principalTable: "Campaigns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CampaignParticipationPeriods",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ParticipantId = table.Column<Guid>(type: "uuid", nullable: false),
                StartedOn = table.Column<DateOnly>(type: "date", nullable: false),
                StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignParticipationPeriods", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignParticipationPeriods_CampaignParticipants_Participa~",
                    column: x => x.ParticipantId,
                    principalTable: "CampaignParticipants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCompletions_ActorUserId",
            table: "CampaignCompletions",
            column: "ActorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCompletions_CampaignId",
            table: "CampaignCompletions",
            column: "CampaignId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignMasterAssignments_CampaignId_UserId",
            table: "CampaignMasterAssignments",
            columns: CampaignParticipantKeyColumns);

        migrationBuilder.CreateIndex(
            name: "IX_CampaignMasterAssignments_Open",
            table: "CampaignMasterAssignments",
            column: "CampaignId",
            unique: true,
            filter: "\"EndedAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignParticipants_UserId",
            table: "CampaignParticipants",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignParticipationPeriods_Open",
            table: "CampaignParticipationPeriods",
            column: "ParticipantId",
            unique: true,
            filter: "\"EndedAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Campaigns_CreatorUserId",
            table: "Campaigns",
            column: "CreatorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Campaigns_GameId",
            table: "Campaigns",
            column: "GameId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CampaignCompletions");

        migrationBuilder.DropTable(
            name: "CampaignMasterAssignments");

        migrationBuilder.DropTable(
            name: "CampaignParticipationPeriods");

        migrationBuilder.DropTable(
            name: "CampaignParticipants");

        migrationBuilder.DropTable(
            name: "Campaigns");
    }
}
