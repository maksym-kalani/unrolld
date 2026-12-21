using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class RemoveAdminAvailability : Migration
{
    private static readonly string[] AvailabilityColumns = ["Id", "Revision"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "AdminAvailability");

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AdminAvailability",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false),
                Revision = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdminAvailability", x => x.Id);
            });

        migrationBuilder.InsertData(
            table: "AdminAvailability",
            columns: AvailabilityColumns,
            values: [1, Guid.Empty]);
    }
}
