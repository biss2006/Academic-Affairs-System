using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261212005519_PortalAnnouncements : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PortalAnnouncements",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                Title = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                Content = table.Column<string>(type: "varchar(10000)", maxLength: 10000, nullable: false),
                Category = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                Publisher = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                IsPublished = table.Column<bool>(type: "tinyint(1)", nullable: false),
                IsPinned = table.Column<bool>(type: "tinyint(1)", nullable: false),
                StartsAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                EndsAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PortalAnnouncements", x => x.Id);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_PortalAnnouncements_IsPublished_StartsAt_EndsAt",
            table: "PortalAnnouncements",
            columns: new[] { "IsPublished", "StartsAt", "EndsAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PortalAnnouncements");
    }
}
