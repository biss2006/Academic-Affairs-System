using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261121040745_TuitionCreditSnapshots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "CurrentCreditSnapshotId",
            table: "TuitionBills",
            type: "char(36)",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "TuitionCreditSnapshots",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                TuitionBillId = table.Column<Guid>(type: "char(36)", nullable: false),
                CreditCount = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: false),
                CreditFee = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                CreditUnitPrice = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                CalculatedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                CalculatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                CoursesJson = table.Column<string>(type: "longtext", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TuitionCreditSnapshots", x => x.Id);
                table.ForeignKey(
                    name: "FK_TuitionCreditSnapshots_TuitionBills_TuitionBillId",
                    column: x => x.TuitionBillId,
                    principalTable: "TuitionBills",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_TuitionCreditSnapshots_TuitionBillId_CalculatedAt",
            table: "TuitionCreditSnapshots",
            columns: new[] { "TuitionBillId", "CalculatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TuitionCreditSnapshots");

        migrationBuilder.DropColumn(
            name: "CurrentCreditSnapshotId",
            table: "TuitionBills");
    }
}
