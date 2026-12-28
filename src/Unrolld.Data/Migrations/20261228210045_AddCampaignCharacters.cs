using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

/// <inheritdoc />
public partial class AddCampaignCharacters : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CampaignCharacters",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CampaignParticipantId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                PictureId = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignCharacters", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignCharacters_CampaignParticipants_CampaignParticipant~",
                    column: x => x.CampaignParticipantId,
                    principalTable: "CampaignParticipants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignCharacters_StoredFiles_PictureId",
                    column: x => x.PictureId,
                    principalTable: "StoredFiles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CampaignCharacterActivityPeriods",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CharacterId = table.Column<Guid>(type: "uuid", nullable: false),
                StartedOn = table.Column<DateOnly>(type: "date", nullable: false),
                StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignCharacterActivityPeriods", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignCharacterActivityPeriods_CampaignCharacters_Charact~",
                    column: x => x.CharacterId,
                    principalTable: "CampaignCharacters",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCharacterActivityPeriods_CharacterId",
            table: "CampaignCharacterActivityPeriods",
            column: "CharacterId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCharacterActivityPeriods_Open",
            table: "CampaignCharacterActivityPeriods",
            column: "CharacterId",
            unique: true,
            filter: "\"EndedAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCharacters_CampaignParticipantId",
            table: "CampaignCharacters",
            column: "CampaignParticipantId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignCharacters_PictureId",
            table: "CampaignCharacters",
            column: "PictureId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CampaignCharacterActivityPeriods");

        migrationBuilder.DropTable(
            name: "CampaignCharacters");
    }
}
