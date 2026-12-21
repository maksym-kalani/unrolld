using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

/// <inheritdoc />
public partial class AddGameSystemReviews : Migration
{
    private static readonly string[] GameSystemReviewIndexColumns = ["GameSystemId", "AuthorId"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GameSystemReviews",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                GameSystemId = table.Column<Guid>(type: "uuid", nullable: false),
                AuthorId = table.Column<string>(type: "text", nullable: false),
                Rating = table.Column<int>(type: "integer", nullable: false),
                Text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GameSystemReviews", x => x.Id);
                table.ForeignKey(
                    name: "FK_GameSystemReviews_AspNetUsers_AuthorId",
                    column: x => x.AuthorId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_GameSystemReviews_GameSystems_GameSystemId",
                    column: x => x.GameSystemId,
                    principalTable: "GameSystems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_GameSystemReviews_AuthorId",
            table: "GameSystemReviews",
            column: "AuthorId");

        migrationBuilder.CreateIndex(
            name: "IX_GameSystemReviews_GameSystemId_AuthorId",
            table: "GameSystemReviews",
            columns: GameSystemReviewIndexColumns,
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GameSystemReviews");
    }
}
