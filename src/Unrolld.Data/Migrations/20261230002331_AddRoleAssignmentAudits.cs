using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Unrolld.Data.Migrations;

public partial class AddRoleAssignmentAudits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RoleAssignmentAudits",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                ActorUserId = table.Column<long>(type: "bigint", nullable: false),
                TargetUserId = table.Column<long>(type: "bigint", nullable: false),
                Role = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                AssignedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RoleAssignmentAudits", x => x.Id);
                table.ForeignKey(
                    name: "FK_RoleAssignmentAudits_AspNetUsers_ActorUserId",
                    column: x => x.ActorUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_RoleAssignmentAudits_AspNetUsers_TargetUserId",
                    column: x => x.TargetUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RoleAssignmentAudits_ActorUserId",
            table: "RoleAssignmentAudits",
            column: "ActorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_RoleAssignmentAudits_TargetUserId",
            table: "RoleAssignmentAudits",
            column: "TargetUserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RoleAssignmentAudits");
    }
}
