using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class AddYearlyRecaps : Migration
{
    private static readonly string[] RecapIndexColumns = ["UserId", "Year"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "RecapId",
            table: "Notifications",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "Year",
            table: "Notifications",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "UserRecaps",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                UserId = table.Column<long>(type: "bigint", nullable: false),
                Year = table.Column<int>(type: "integer", nullable: false),
                PeriodStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                PeriodEndDateExclusive = table.Column<DateOnly>(type: "date", nullable: false),
                GeneratedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Metrics = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserRecaps", x => x.Id);
                table.ForeignKey(
                    name: "FK_UserRecaps_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "YearlyRecapProgress",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                FirstIssueYear = table.Column<int>(type: "integer", nullable: false),
                NextIssueYear = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_YearlyRecapProgress", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_UserRecaps_UserId_Year",
            table: "UserRecaps",
            columns: RecapIndexColumns,
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "UserRecaps");

        migrationBuilder.DropTable(
            name: "YearlyRecapProgress");

        migrationBuilder.DropColumn(
            name: "RecapId",
            table: "Notifications");

        migrationBuilder.DropColumn(
            name: "Year",
            table: "Notifications");
    }
}
