using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261201030452_ApprovalApplicationWindows : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApprovalApplicationWindows",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                ApprovalType = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                StartsAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                EndsAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApprovalApplicationWindows", x => x.Id);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_ApprovalApplicationWindows_ApprovalType",
            table: "ApprovalApplicationWindows",
            column: "ApprovalType",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ApprovalApplicationWindows");
    }
}
