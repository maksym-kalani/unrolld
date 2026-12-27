using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class AddUserFollows : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "UserFollows",
            columns: table => new
            {
                FollowerId = table.Column<string>(type: "text", nullable: false),
                FollowedId = table.Column<string>(type: "text", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserFollows", x => new { x.FollowerId, x.FollowedId });
                table.ForeignKey(
                    name: "FK_UserFollows_AspNetUsers_FollowedId",
                    column: x => x.FollowedId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_UserFollows_AspNetUsers_FollowerId",
                    column: x => x.FollowerId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_UserFollows_FollowedId_FollowerId",
            table: "UserFollows",
            columns: ["FollowedId", "FollowerId"]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "UserFollows");
    }
}
