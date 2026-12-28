using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class AddCampaignHistory : Migration
{
    private static readonly string[] AssignmentKeyColumns = ["CampaignId", "Id"];
    private static readonly string[] PreviousAssignmentKeyColumns = ["CampaignId", "PreviousAssignmentId"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "EndCause",
            table: "CampaignParticipationPeriods",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EndedByUserId",
            table: "CampaignParticipationPeriods",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "StartCause",
            table: "CampaignParticipationPeriods",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "StartedByUserId",
            table: "CampaignParticipationPeriods",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "EndedByUserId",
            table: "CampaignMasterAssignments",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "PreviousAssignmentId",
            table: "CampaignMasterAssignments",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "StartCause",
            table: "CampaignMasterAssignments",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "StartedByUserId",
            table: "CampaignMasterAssignments",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "Cause",
            table: "CampaignCompletions",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "PreviousStatus",
            table: "CampaignCompletions",
            type: "character varying(7)",
            maxLength: 7,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddUniqueConstraint(
            name: "AK_CampaignMasterAssignments_CampaignId_Id",
            table: "CampaignMasterAssignments",
            columns: AssignmentKeyColumns);

        migrationBuilder.CreateTable(
            name: "CampaignLifecycleChanges",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CampaignId = table.Column<Guid>(type: "uuid", nullable: false),
                Kind = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                ActorUserId = table.Column<string>(type: "text", nullable: false),
                EffectiveOn = table.Column<DateOnly>(type: "date", nullable: false),
                RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                PreviousIsOneshot = table.Column<bool>(type: "boolean", nullable: true),
                NewIsOneshot = table.Column<bool>(type: "boolean", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CampaignLifecycleChanges", x => x.Id);
                table.ForeignKey(
                    name: "FK_CampaignLifecycleChanges_AspNetUsers_ActorUserId",
                    column: x => x.ActorUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CampaignLifecycleChanges_Campaigns_CampaignId",
                    column: x => x.CampaignId,
                    principalTable: "Campaigns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CampaignParticipationPeriods_EndedByUserId",
            table: "CampaignParticipationPeriods",
            column: "EndedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignParticipationPeriods_StartedByUserId",
            table: "CampaignParticipationPeriods",
            column: "StartedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignMasterAssignments_CampaignId_PreviousAssignmentId",
            table: "CampaignMasterAssignments",
            columns: PreviousAssignmentKeyColumns);

        migrationBuilder.CreateIndex(
            name: "IX_CampaignMasterAssignments_EndedByUserId",
            table: "CampaignMasterAssignments",
            column: "EndedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignMasterAssignments_StartedByUserId",
            table: "CampaignMasterAssignments",
            column: "StartedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignLifecycleChanges_ActorUserId",
            table: "CampaignLifecycleChanges",
            column: "ActorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_CampaignLifecycleChanges_CampaignId",
            table: "CampaignLifecycleChanges",
            column: "CampaignId");

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignMasterAssignments_AspNetUsers_EndedByUserId",
            table: "CampaignMasterAssignments",
            column: "EndedByUserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignMasterAssignments_AspNetUsers_StartedByUserId",
            table: "CampaignMasterAssignments",
            column: "StartedByUserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignMasterAssignments_CampaignMasterAssignments_Campaig~",
            table: "CampaignMasterAssignments",
            columns: PreviousAssignmentKeyColumns,
            principalTable: "CampaignMasterAssignments",
            principalColumns: AssignmentKeyColumns,
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignParticipationPeriods_AspNetUsers_EndedByUserId",
            table: "CampaignParticipationPeriods",
            column: "EndedByUserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CampaignParticipationPeriods_AspNetUsers_StartedByUserId",
            table: "CampaignParticipationPeriods",
            column: "StartedByUserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_CampaignMasterAssignments_AspNetUsers_EndedByUserId",
            table: "CampaignMasterAssignments");

        migrationBuilder.DropForeignKey(
            name: "FK_CampaignMasterAssignments_AspNetUsers_StartedByUserId",
            table: "CampaignMasterAssignments");

        migrationBuilder.DropForeignKey(
            name: "FK_CampaignMasterAssignments_CampaignMasterAssignments_Campaig~",
            table: "CampaignMasterAssignments");

        migrationBuilder.DropForeignKey(
            name: "FK_CampaignParticipationPeriods_AspNetUsers_EndedByUserId",
            table: "CampaignParticipationPeriods");

        migrationBuilder.DropForeignKey(
            name: "FK_CampaignParticipationPeriods_AspNetUsers_StartedByUserId",
            table: "CampaignParticipationPeriods");

        migrationBuilder.DropTable(
            name: "CampaignLifecycleChanges");

        migrationBuilder.DropIndex(
            name: "IX_CampaignParticipationPeriods_EndedByUserId",
            table: "CampaignParticipationPeriods");

        migrationBuilder.DropIndex(
            name: "IX_CampaignParticipationPeriods_StartedByUserId",
            table: "CampaignParticipationPeriods");

        migrationBuilder.DropUniqueConstraint(
            name: "AK_CampaignMasterAssignments_CampaignId_Id",
            table: "CampaignMasterAssignments");

        migrationBuilder.DropIndex(
            name: "IX_CampaignMasterAssignments_CampaignId_PreviousAssignmentId",
            table: "CampaignMasterAssignments");

        migrationBuilder.DropIndex(
            name: "IX_CampaignMasterAssignments_EndedByUserId",
            table: "CampaignMasterAssignments");

        migrationBuilder.DropIndex(
            name: "IX_CampaignMasterAssignments_StartedByUserId",
            table: "CampaignMasterAssignments");

        migrationBuilder.DropColumn(
            name: "EndCause",
            table: "CampaignParticipationPeriods");

        migrationBuilder.DropColumn(
            name: "EndedByUserId",
            table: "CampaignParticipationPeriods");

        migrationBuilder.DropColumn(
            name: "StartCause",
            table: "CampaignParticipationPeriods");

        migrationBuilder.DropColumn(
            name: "StartedByUserId",
            table: "CampaignParticipationPeriods");

        migrationBuilder.DropColumn(
            name: "EndedByUserId",
            table: "CampaignMasterAssignments");

        migrationBuilder.DropColumn(
            name: "PreviousAssignmentId",
            table: "CampaignMasterAssignments");

        migrationBuilder.DropColumn(
            name: "StartCause",
            table: "CampaignMasterAssignments");

        migrationBuilder.DropColumn(
            name: "StartedByUserId",
            table: "CampaignMasterAssignments");

        migrationBuilder.DropColumn(
            name: "Cause",
            table: "CampaignCompletions");

        migrationBuilder.DropColumn(
            name: "PreviousStatus",
            table: "CampaignCompletions");
    }
}
