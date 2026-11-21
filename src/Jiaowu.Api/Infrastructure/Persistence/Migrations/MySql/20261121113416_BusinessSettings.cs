using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261121113416_BusinessSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BusinessSettings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                BrandName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                InstitutionName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                ProductName = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                ShortName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                Tagline = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                IssuingOffice = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                DocumentNumberPrefix = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                GradeAppealWindowDays = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BusinessSettings", x => x.Id);
            })
            .Annotation("MySQL:Charset", "utf8mb4");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BusinessSettings");
    }
}
