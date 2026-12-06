using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class AccountWriteCoordination : Migration
{
    private static readonly string[] AvailabilityColumns = ["Id", "Revision"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_UserBans_AspNetUsers_UserId",
            table: "UserBans");

        migrationBuilder.AlterColumn<string>(
            name: "UserId",
            table: "UserBans",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text");

        migrationBuilder.AddColumn<Guid>(
            name: "WriteRevision",
            table: "AspNetUsers",
            type: "uuid",
            nullable: false,
            defaultValue: Guid.Empty);

        migrationBuilder.CreateTable(
            name: "AdminAvailability",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false),
                Revision = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdminAvailability", x => x.Id);
            });

        migrationBuilder.InsertData(
            table: "AdminAvailability",
            columns: AvailabilityColumns,
            values: [1, Guid.Empty]);

        migrationBuilder.AddForeignKey(
            name: "FK_UserBans_AspNetUsers_UserId",
            table: "UserBans",
            column: "UserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Anonymous retained histories cannot restore deleted account identities.");
}
