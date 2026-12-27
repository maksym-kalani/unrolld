using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class RenameNotificationKindsToCampaign : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "Kind",
            table: "Notifications",
            type: "character varying(26)",
            maxLength: 26,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(22)",
            oldMaxLength: 22);

        migrationBuilder.UpdateData(
            table: "Notifications",
            keyColumns: ["Kind"],
            keyColumnTypes: ["character varying(26)"],
            keyValues: new object[,]
            {
                { "GameCompleted" },
                { "GameParticipantLeft" },
                { "GameParticipantRemoved" },
                { "GameMasterChanged" },
            },
            columns: ["Kind"],
            columnTypes: ["character varying(26)"],
            values: new object[,]
            {
                { "CampaignCompleted" },
                { "CampaignParticipantLeft" },
                { "CampaignParticipantRemoved" },
                { "CampaignMasterChanged" },
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.UpdateData(
            table: "Notifications",
            keyColumns: ["Kind"],
            keyColumnTypes: ["character varying(26)"],
            keyValues: new object[,]
            {
                { "CampaignCompleted" },
                { "CampaignParticipantLeft" },
                { "CampaignParticipantRemoved" },
                { "CampaignMasterChanged" },
            },
            columns: ["Kind"],
            columnTypes: ["character varying(26)"],
            values: new object[,]
            {
                { "GameCompleted" },
                { "GameParticipantLeft" },
                { "GameParticipantRemoved" },
                { "GameMasterChanged" },
            });

        migrationBuilder.AlterColumn<string>(
            name: "Kind",
            table: "Notifications",
            type: "character varying(22)",
            maxLength: 22,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(26)",
            oldMaxLength: 26);
    }
}
