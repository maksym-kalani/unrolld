using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class AddGameSystemLinks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "Description",
            table: "GameSystems",
            type: "character varying(5000)",
            maxLength: 5000,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(2000)",
            oldMaxLength: 2000,
            oldNullable: true);

        migrationBuilder.CreateTable(
            name: "GameSystemLinks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                GameSystemId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GameSystemLinks", x => x.Id);
                table.ForeignKey(
                    name: "FK_GameSystemLinks_GameSystems_GameSystemId",
                    column: x => x.GameSystemId,
                    principalTable: "GameSystems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_GameSystemLinks_GameSystemId",
            table: "GameSystemLinks",
            column: "GameSystemId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GameSystemLinks");

        migrationBuilder.AlterColumn<string>(
            name: "Description",
            table: "GameSystems",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(5000)",
            oldMaxLength: 5000,
            oldNullable: true);
    }
}
