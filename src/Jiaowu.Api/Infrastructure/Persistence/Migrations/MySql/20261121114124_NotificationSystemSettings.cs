using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261121114124_NotificationSystemSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "NotificationSystemSettings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                EmailEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                EmailFromAddress = table.Column<string>(type: "varchar(320)", maxLength: 320, nullable: false),
                EmailFromName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                MaxAttempts = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_NotificationSystemSettings", x => x.Id);
            })
            .Annotation("MySQL:Charset", "utf8mb4");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "NotificationSystemSettings");
    }
}
