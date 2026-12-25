using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class RenameGameSystemsToGames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "GameSystems" RENAME TO "Games";
            ALTER TABLE "GameSystemLinks" RENAME TO "GameLinks";
            ALTER TABLE "GameSystemTags" RENAME TO "GameTags";
            ALTER TABLE "UserFavoriteGameSystems" RENAME TO "UserFavoriteGames";

            ALTER TABLE "GameLinks" RENAME COLUMN "GameSystemId" TO "GameId";
            ALTER TABLE "GameTags" RENAME COLUMN "GameSystemId" TO "GameId";
            ALTER TABLE "UserFavoriteGames" RENAME COLUMN "GameSystemId" TO "GameId";
            ALTER TABLE "Reviews" RENAME COLUMN "GameSystemId" TO "GameId";
            ALTER TABLE "StoredFiles" RENAME COLUMN "GameSystemId" TO "GameId";

            ALTER TABLE "Games" RENAME CONSTRAINT "PK_GameSystems" TO "PK_Games";
            ALTER TABLE "Games" RENAME CONSTRAINT "FK_GameSystems_StoredFiles_ArtworkId" TO "FK_Games_StoredFiles_ArtworkId";
            ALTER TABLE "Games" RENAME CONSTRAINT "FK_GameSystems_StoredFiles_LogoId" TO "FK_Games_StoredFiles_LogoId";
            ALTER TABLE "GameLinks" RENAME CONSTRAINT "PK_GameSystemLinks" TO "PK_GameLinks";
            ALTER TABLE "GameLinks" RENAME CONSTRAINT "FK_GameSystemLinks_GameSystems_GameSystemId" TO "FK_GameLinks_Games_GameId";
            ALTER TABLE "GameTags" RENAME CONSTRAINT "PK_GameSystemTags" TO "PK_GameTags";
            ALTER TABLE "GameTags" RENAME CONSTRAINT "FK_GameSystemTags_GameSystems_GameSystemId" TO "FK_GameTags_Games_GameId";
            ALTER TABLE "UserFavoriteGames" RENAME CONSTRAINT "PK_UserFavoriteGameSystems" TO "PK_UserFavoriteGames";
            ALTER TABLE "UserFavoriteGames" RENAME CONSTRAINT "FK_UserFavoriteGameSystems_AspNetUsers_UserId" TO "FK_UserFavoriteGames_AspNetUsers_UserId";
            ALTER TABLE "UserFavoriteGames" RENAME CONSTRAINT "FK_UserFavoriteGameSystems_GameSystems_GameSystemId" TO "FK_UserFavoriteGames_Games_GameId";
            ALTER TABLE "Reviews" RENAME CONSTRAINT "FK_Reviews_GameSystems_GameSystemId" TO "FK_Reviews_Games_GameId";
            ALTER TABLE "StoredFiles" RENAME CONSTRAINT "FK_StoredFiles_GameSystems_GameSystemId" TO "FK_StoredFiles_Games_GameId";

            ALTER INDEX "IX_GameSystems_ArtworkId" RENAME TO "IX_Games_ArtworkId";
            ALTER INDEX "IX_GameSystems_LogoId" RENAME TO "IX_Games_LogoId";
            ALTER INDEX "IX_GameSystemLinks_GameSystemId" RENAME TO "IX_GameLinks_GameId";
            ALTER INDEX "IX_GameSystemTags_GameSystemId_Value" RENAME TO "IX_GameTags_GameId_Value";
            ALTER INDEX "IX_UserFavoriteGameSystems_GameSystemId" RENAME TO "IX_UserFavoriteGames_GameId";
            ALTER INDEX "IX_Reviews_GameSystemId_AuthorId" RENAME TO "IX_Reviews_GameId_AuthorId";
            ALTER INDEX "IX_StoredFiles_GameSystemId" RENAME TO "IX_StoredFiles_GameId";
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "Games" RENAME TO "GameSystems";
            ALTER TABLE "GameLinks" RENAME TO "GameSystemLinks";
            ALTER TABLE "GameTags" RENAME TO "GameSystemTags";
            ALTER TABLE "UserFavoriteGames" RENAME TO "UserFavoriteGameSystems";

            ALTER TABLE "GameSystemLinks" RENAME COLUMN "GameId" TO "GameSystemId";
            ALTER TABLE "GameSystemTags" RENAME COLUMN "GameId" TO "GameSystemId";
            ALTER TABLE "UserFavoriteGameSystems" RENAME COLUMN "GameId" TO "GameSystemId";
            ALTER TABLE "Reviews" RENAME COLUMN "GameId" TO "GameSystemId";
            ALTER TABLE "StoredFiles" RENAME COLUMN "GameId" TO "GameSystemId";

            ALTER TABLE "GameSystems" RENAME CONSTRAINT "PK_Games" TO "PK_GameSystems";
            ALTER TABLE "GameSystems" RENAME CONSTRAINT "FK_Games_StoredFiles_ArtworkId" TO "FK_GameSystems_StoredFiles_ArtworkId";
            ALTER TABLE "GameSystems" RENAME CONSTRAINT "FK_Games_StoredFiles_LogoId" TO "FK_GameSystems_StoredFiles_LogoId";
            ALTER TABLE "GameSystemLinks" RENAME CONSTRAINT "PK_GameLinks" TO "PK_GameSystemLinks";
            ALTER TABLE "GameSystemLinks" RENAME CONSTRAINT "FK_GameLinks_Games_GameId" TO "FK_GameSystemLinks_GameSystems_GameSystemId";
            ALTER TABLE "GameSystemTags" RENAME CONSTRAINT "PK_GameTags" TO "PK_GameSystemTags";
            ALTER TABLE "GameSystemTags" RENAME CONSTRAINT "FK_GameTags_Games_GameId" TO "FK_GameSystemTags_GameSystems_GameSystemId";
            ALTER TABLE "UserFavoriteGameSystems" RENAME CONSTRAINT "PK_UserFavoriteGames" TO "PK_UserFavoriteGameSystems";
            ALTER TABLE "UserFavoriteGameSystems" RENAME CONSTRAINT "FK_UserFavoriteGames_AspNetUsers_UserId" TO "FK_UserFavoriteGameSystems_AspNetUsers_UserId";
            ALTER TABLE "UserFavoriteGameSystems" RENAME CONSTRAINT "FK_UserFavoriteGames_Games_GameId" TO "FK_UserFavoriteGameSystems_GameSystems_GameSystemId";
            ALTER TABLE "Reviews" RENAME CONSTRAINT "FK_Reviews_Games_GameId" TO "FK_Reviews_GameSystems_GameSystemId";
            ALTER TABLE "StoredFiles" RENAME CONSTRAINT "FK_StoredFiles_Games_GameId" TO "FK_StoredFiles_GameSystems_GameSystemId";

            ALTER INDEX "IX_Games_ArtworkId" RENAME TO "IX_GameSystems_ArtworkId";
            ALTER INDEX "IX_Games_LogoId" RENAME TO "IX_GameSystems_LogoId";
            ALTER INDEX "IX_GameLinks_GameId" RENAME TO "IX_GameSystemLinks_GameSystemId";
            ALTER INDEX "IX_GameTags_GameId_Value" RENAME TO "IX_GameSystemTags_GameSystemId_Value";
            ALTER INDEX "IX_UserFavoriteGames_GameId" RENAME TO "IX_UserFavoriteGameSystems_GameSystemId";
            ALTER INDEX "IX_Reviews_GameId_AuthorId" RENAME TO "IX_Reviews_GameSystemId_AuthorId";
            ALTER INDEX "IX_StoredFiles_GameId" RENAME TO "IX_StoredFiles_GameSystemId";
            """);
    }
}
