using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class SeedRolesAndAdmin : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.InsertData(
            table: "AspNetRoles",
            columns: ["Name", "NormalizedName", "ConcurrencyStamp"],
            values: new object[,]
            {
                { "Admin", "ADMIN", Guid.NewGuid().ToString() },
                { "Moderator", "MODERATOR", Guid.NewGuid().ToString() },
                { "User", "USER", Guid.NewGuid().ToString() },
            });

        migrationBuilder.InsertData(
            table: "AspNetUsers",
            columns:
            [
                "UserName", "NormalizedUserName", "Email", "NormalizedEmail",
                "EmailConfirmed", "PasswordHash", "SecurityStamp", "ConcurrencyStamp",
                "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount", "CreatedAt",
            ],
            values:
            [
                "admin@rpgdemo.local", "ADMIN@RPGDEMO.LOCAL", "admin@rpgdemo.local", "ADMIN@RPGDEMO.LOCAL",
                true,
                "AQAAAAIAAYagAAAAEEsUBTLjgCg2QuCCjVmcC9wdFPCMFY+GmxqMiyKoxdVB5ilZiuhtKnXsslyBdhB4Nw==",
                Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), false, false, true, 0, DateTime.UtcNow,
            ]);

        migrationBuilder.Sql("""
            INSERT INTO "AspNetUserRoles" ("UserId", "RoleId")
            SELECT users."Id", roles."Id"
            FROM "AspNetUsers" AS users CROSS JOIN "AspNetRoles" AS roles
            WHERE users."NormalizedUserName" = 'ADMIN@RPGDEMO.LOCAL' AND roles."NormalizedName" = 'ADMIN';
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DELETE FROM "AspNetUserRoles"
            WHERE "UserId" IN (SELECT "Id" FROM "AspNetUsers" WHERE "NormalizedUserName" = 'ADMIN@RPGDEMO.LOCAL');
            """);
        migrationBuilder.DeleteData(
            table: "AspNetUsers",
            keyColumn: "NormalizedUserName",
            keyValue: "ADMIN@RPGDEMO.LOCAL");
        migrationBuilder.DeleteData(
            table: "AspNetRoles",
            keyColumn: "NormalizedName",
            keyValues: ["ADMIN", "MODERATOR", "USER"]);
    }
}
