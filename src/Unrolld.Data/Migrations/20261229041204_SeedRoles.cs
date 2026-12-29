using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class SeedRoles : Migration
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
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DeleteData(
            table: "AspNetRoles",
            keyColumn: "NormalizedName",
            keyValues: ["ADMIN", "MODERATOR", "USER"]);
    }
}
