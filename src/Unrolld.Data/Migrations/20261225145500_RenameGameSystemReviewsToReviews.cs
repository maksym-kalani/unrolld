using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class RenameGameSystemReviewsToReviews : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "GameSystemReviews" RENAME TO "Reviews";
            ALTER TABLE "Reviews" RENAME CONSTRAINT "PK_GameSystemReviews" TO "PK_Reviews";
            ALTER TABLE "Reviews" RENAME CONSTRAINT "FK_GameSystemReviews_AspNetUsers_AuthorId" TO "FK_Reviews_AspNetUsers_AuthorId";
            ALTER TABLE "Reviews" RENAME CONSTRAINT "FK_GameSystemReviews_GameSystems_GameSystemId" TO "FK_Reviews_GameSystems_GameSystemId";
            ALTER INDEX "IX_GameSystemReviews_AuthorId" RENAME TO "IX_Reviews_AuthorId";
            ALTER INDEX "IX_GameSystemReviews_GameSystemId_AuthorId" RENAME TO "IX_Reviews_GameSystemId_AuthorId";
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "Reviews" RENAME TO "GameSystemReviews";
            ALTER TABLE "GameSystemReviews" RENAME CONSTRAINT "PK_Reviews" TO "PK_GameSystemReviews";
            ALTER TABLE "GameSystemReviews" RENAME CONSTRAINT "FK_Reviews_AspNetUsers_AuthorId" TO "FK_GameSystemReviews_AspNetUsers_AuthorId";
            ALTER TABLE "GameSystemReviews" RENAME CONSTRAINT "FK_Reviews_GameSystems_GameSystemId" TO "FK_GameSystemReviews_GameSystems_GameSystemId";
            ALTER INDEX "IX_Reviews_AuthorId" RENAME TO "IX_GameSystemReviews_AuthorId";
            ALTER INDEX "IX_Reviews_GameSystemId_AuthorId" RENAME TO "IX_GameSystemReviews_GameSystemId_AuthorId";
            """);
    }
}
