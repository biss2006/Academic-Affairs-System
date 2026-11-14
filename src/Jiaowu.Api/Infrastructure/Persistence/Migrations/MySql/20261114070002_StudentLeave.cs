using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261114070002_StudentLeave : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "StudentLeaves",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                Type = table.Column<int>(type: "int", nullable: false),
                StartAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                EndAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                ReviewComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StudentLeaves", x => x.Id);
                table.ForeignKey(
                    name: "FK_StudentLeaves_Students_StudentId",
                    column: x => x.StudentId,
                    principalTable: "Students",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_StudentLeaves_Status_CreatedAt",
            table: "StudentLeaves",
            columns: new[] { "Status", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_StudentLeaves_StudentId_CreatedAt",
            table: "StudentLeaves",
            columns: new[] { "StudentId", "CreatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "StudentLeaves");
    }
}
