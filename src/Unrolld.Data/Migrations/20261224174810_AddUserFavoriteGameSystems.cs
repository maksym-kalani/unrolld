using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

/// <inheritdoc />
public partial class AddUserFavoriteGameSystems : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "UserFavoriteGameSystems",
            columns: table => new
            {
                UserId = table.Column<string>(type: "text", nullable: false),
                GameSystemId = table.Column<Guid>(type: "uuid", nullable: false),
                AddedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserFavoriteGameSystems", x => new { x.UserId, x.GameSystemId });
                table.ForeignKey(
                    name: "FK_UserFavoriteGameSystems_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_UserFavoriteGameSystems_GameSystems_GameSystemId",
                    column: x => x.GameSystemId,
                    principalTable: "GameSystems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_UserFavoriteGameSystems_GameSystemId",
            table: "UserFavoriteGameSystems",
            column: "GameSystemId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "UserFavoriteGameSystems");
    }
}
