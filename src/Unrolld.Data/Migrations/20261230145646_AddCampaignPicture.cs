using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class AddCampaignPicture : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "PictureId",
            table: "Campaigns",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Campaigns_PictureId",
            table: "Campaigns",
            column: "PictureId");

        migrationBuilder.AddForeignKey(
            name: "FK_Campaigns_StoredFiles_PictureId",
            table: "Campaigns",
            column: "PictureId",
            principalTable: "StoredFiles",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Campaigns_StoredFiles_PictureId",
            table: "Campaigns");

        migrationBuilder.DropIndex(
            name: "IX_Campaigns_PictureId",
            table: "Campaigns");

        migrationBuilder.DropColumn(
            name: "PictureId",
            table: "Campaigns");
    }
}
