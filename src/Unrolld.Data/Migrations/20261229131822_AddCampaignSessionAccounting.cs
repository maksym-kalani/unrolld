using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class AddCampaignSessionAccounting : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsDateCorrected",
            table: "CampaignSessions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateOnly>(
            name: "ScheduledOn",
            table: "CampaignSessions",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "TrackingStartDate",
            table: "Campaigns",
            type: "date",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "CampaignScheduleRevisions",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                CampaignId = table.Column<long>(type: "bigint", nullable: false),
                EffectiveOn = table.Column<DateOnly>(type: "date", nullable: false),
                Revision = table.Column<int>(type: "integer", nullable: false),
                Weekdays = table.Column<string[]>(type: "text[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignScheduleRevisions", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignScheduleRevisions_Campaigns_CampaignId",
                    column: x => x.CampaignId,
                    principalTable: "Campaigns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CampaignSessionAbsences",
            columns: table => new
            {
                SessionId = table.Column<long>(type: "bigint", nullable: false),
                ParticipantId = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignSessionAbsences", x => new { x.SessionId, x.ParticipantId });
                table.ForeignKey(
                    name: "FK_CampaignSessionAbsences_CampaignParticipants_ParticipantId",
                    column: x => x.ParticipantId,
                    principalTable: "CampaignParticipants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignSessionAbsences_CampaignSessions_SessionId",
                    column: x => x.SessionId,
                    principalTable: "CampaignSessions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CampaignSkippedOccurrences",
            columns: table => new
            {
                CampaignId = table.Column<long>(type: "bigint", nullable: false),
                ScheduledOn = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignSkippedOccurrences", x => new { x.CampaignId, x.ScheduledOn });
                table.ForeignKey(
                    name: "FK_CampaignSkippedOccurrences_Campaigns_CampaignId",
                    column: x => x.CampaignId,
                    principalTable: "Campaigns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CampaignSessions_CampaignId_ScheduledOn",
            table: "CampaignSessions",
            columns: ["CampaignId", "ScheduledOn"],
            unique: true,
            filter: "\"ScheduledOn\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignScheduleRevisions_CampaignId_Revision",
            table: "CampaignScheduleRevisions",
            columns: ["CampaignId", "Revision"],
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CampaignSessionAbsences_ParticipantId",
            table: "CampaignSessionAbsences",
            column: "ParticipantId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CampaignScheduleRevisions");

        migrationBuilder.DropTable(
            name: "CampaignSessionAbsences");

        migrationBuilder.DropTable(
            name: "CampaignSkippedOccurrences");

        migrationBuilder.DropIndex(
            name: "IX_CampaignSessions_CampaignId_ScheduledOn",
            table: "CampaignSessions");

        migrationBuilder.DropColumn(
            name: "IsDateCorrected",
            table: "CampaignSessions");

        migrationBuilder.DropColumn(
            name: "ScheduledOn",
            table: "CampaignSessions");

        migrationBuilder.DropColumn(
            name: "TrackingStartDate",
            table: "Campaigns");
    }
}
