using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

/// <inheritdoc />
public partial class AddGameSystemTags : Migration
{
    private static readonly string[] GameSystemTagIndexColumns = ["GameSystemId", "Value"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GameSystemTags",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                GameSystemId = table.Column<Guid>(type: "uuid", nullable: false),
                Value = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "C")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GameSystemTags", x => x.Id);
                table.ForeignKey(
                    name: "FK_GameSystemTags_GameSystems_GameSystemId",
                    column: x => x.GameSystemId,
                    principalTable: "GameSystems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_GameSystemTags_GameSystemId_Value",
            table: "GameSystemTags",
            columns: GameSystemTagIndexColumns,
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GameSystemTags");
    }
}
