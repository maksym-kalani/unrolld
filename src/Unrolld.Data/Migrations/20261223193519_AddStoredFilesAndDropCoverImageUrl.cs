using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

/// <inheritdoc />
public partial class AddStoredFilesAndDropCoverImageUrl : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CoverImageUrl",
            table: "GameSystems");

        migrationBuilder.AddColumn<Guid>(
            name: "ArtworkId",
            table: "GameSystems",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "LogoId",
            table: "GameSystems",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ProfilePictureId",
            table: "AspNetUsers",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "StoredFiles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                GameSystemId = table.Column<Guid>(type: "uuid", nullable: true),
                UploaderId = table.Column<string>(type: "text", nullable: false),
                BlobKey = table.Column<Guid>(type: "uuid", nullable: false),
                FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                MediaType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Size = table.Column<long>(type: "bigint", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StoredFiles", x => x.Id);
                table.CheckConstraint("CK_StoredFiles_ParentKind", "(\"Kind\" = 'Picture' AND \"GameSystemId\" IS NULL) OR (\"Kind\" = 'Attachment' AND \"GameSystemId\" IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_StoredFiles_AspNetUsers_UploaderId",
                    column: x => x.UploaderId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_StoredFiles_GameSystems_GameSystemId",
                    column: x => x.GameSystemId,
                    principalTable: "GameSystems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_GameSystems_ArtworkId",
            table: "GameSystems",
            column: "ArtworkId");

        migrationBuilder.CreateIndex(
            name: "IX_GameSystems_LogoId",
            table: "GameSystems",
            column: "LogoId");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUsers_ProfilePictureId",
            table: "AspNetUsers",
            column: "ProfilePictureId");

        migrationBuilder.CreateIndex(
            name: "IX_StoredFiles_BlobKey",
            table: "StoredFiles",
            column: "BlobKey",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StoredFiles_GameSystemId",
            table: "StoredFiles",
            column: "GameSystemId");

        migrationBuilder.CreateIndex(
            name: "IX_StoredFiles_UploaderId",
            table: "StoredFiles",
            column: "UploaderId");

        migrationBuilder.AddForeignKey(
            name: "FK_AspNetUsers_StoredFiles_ProfilePictureId",
            table: "AspNetUsers",
            column: "ProfilePictureId",
            principalTable: "StoredFiles",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_GameSystems_StoredFiles_ArtworkId",
            table: "GameSystems",
            column: "ArtworkId",
            principalTable: "StoredFiles",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_GameSystems_StoredFiles_LogoId",
            table: "GameSystems",
            column: "LogoId",
            principalTable: "StoredFiles",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_AspNetUsers_StoredFiles_ProfilePictureId",
            table: "AspNetUsers");

        migrationBuilder.DropForeignKey(
            name: "FK_GameSystems_StoredFiles_ArtworkId",
            table: "GameSystems");

        migrationBuilder.DropForeignKey(
            name: "FK_GameSystems_StoredFiles_LogoId",
            table: "GameSystems");

        migrationBuilder.DropTable(
            name: "StoredFiles");

        migrationBuilder.DropIndex(
            name: "IX_GameSystems_ArtworkId",
            table: "GameSystems");

        migrationBuilder.DropIndex(
            name: "IX_GameSystems_LogoId",
            table: "GameSystems");

        migrationBuilder.DropIndex(
            name: "IX_AspNetUsers_ProfilePictureId",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "ArtworkId",
            table: "GameSystems");

        migrationBuilder.DropColumn(
            name: "LogoId",
            table: "GameSystems");

        migrationBuilder.DropColumn(
            name: "ProfilePictureId",
            table: "AspNetUsers");

        migrationBuilder.AddColumn<string>(
            name: "CoverImageUrl",
            table: "GameSystems",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);
    }
}
