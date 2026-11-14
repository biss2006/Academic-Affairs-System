using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261114134801_FeeCatalog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FeeCatalogItems",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                Description = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                PresetAmountsJson = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                AllowCustomAmount = table.Column<bool>(type: "tinyint(1)", nullable: false),
                IsEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FeeCatalogItems", x => x.Id);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateTable(
            name: "FeeCatalogPayments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                FeeCatalogItemId = table.Column<Guid>(type: "char(36)", nullable: false),
                StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                RequestId = table.Column<Guid>(type: "char(36)", nullable: false),
                ItemName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                Amount = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FeeCatalogPayments", x => x.Id);
                table.ForeignKey(
                    name: "FK_FeeCatalogPayments_FeeCatalogItems_FeeCatalogItemId",
                    column: x => x.FeeCatalogItemId,
                    principalTable: "FeeCatalogItems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FeeCatalogPayments_Students_StudentId",
                    column: x => x.StudentId,
                    principalTable: "Students",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_FeeCatalogPayments_FeeCatalogItemId",
            table: "FeeCatalogPayments",
            column: "FeeCatalogItemId");

        migrationBuilder.CreateIndex(
            name: "IX_FeeCatalogPayments_StudentId_CreatedAt",
            table: "FeeCatalogPayments",
            columns: new[] { "StudentId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_FeeCatalogPayments_StudentId_RequestId",
            table: "FeeCatalogPayments",
            columns: new[] { "StudentId", "RequestId" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FeeCatalogPayments");

        migrationBuilder.DropTable(
            name: "FeeCatalogItems");
    }
}
