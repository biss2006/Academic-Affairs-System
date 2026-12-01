using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261201084806_StudentIdentityChanges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "StudentIdentityChanges",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                ChangesJson = table.Column<string>(type: "longtext", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                PendingSlot = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: true),
                ReviewComment = table.Column<string>(type: "longtext", nullable: true),
                ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StudentIdentityChanges", x => x.Id);
                table.ForeignKey(
                    name: "FK_StudentIdentityChanges_Students_StudentId",
                    column: x => x.StudentId,
                    principalTable: "Students",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_StudentIdentityChanges_StudentId_PendingSlot",
            table: "StudentIdentityChanges",
            columns: new[] { "StudentId", "PendingSlot" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "StudentIdentityChanges");
    }
}
