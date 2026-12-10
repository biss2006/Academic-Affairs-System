using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261210104559_FilePreviewSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FilePreviewSettings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                Enabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                Mode = table.Column<int>(type: "int", nullable: false),
                Endpoint = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: false),
                PublicBaseUrl = table.Column<string>(type: "varchar(512)", maxLength: 512, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FilePreviewSettings", x => x.Id);
            })
            .Annotation("MySQL:Charset", "utf8mb4");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FilePreviewSettings");
    }
}
