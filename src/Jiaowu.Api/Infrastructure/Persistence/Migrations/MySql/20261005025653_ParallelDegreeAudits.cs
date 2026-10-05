using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ParallelDegreeAudits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CalculationError",
                table: "GraduationAuditBatches",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CalculationStatus",
                table: "GraduationAuditBatches",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<Guid>(
                name: "GraduationAuditResultId",
                table: "DegreeAwardResults",
                type: "char(36)",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "char(36)");

            migrationBuilder.AddColumn<string>(
                name: "CalculationError",
                table: "DegreeAwardBatches",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CalculationStatus",
                table: "DegreeAwardBatches",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "EnrollmentYear",
                table: "DegreeAwardBatches",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CalculationError",
                table: "GraduationAuditBatches");

            migrationBuilder.DropColumn(
                name: "CalculationStatus",
                table: "GraduationAuditBatches");

            migrationBuilder.DropColumn(
                name: "CalculationError",
                table: "DegreeAwardBatches");

            migrationBuilder.DropColumn(
                name: "CalculationStatus",
                table: "DegreeAwardBatches");

            migrationBuilder.DropColumn(
                name: "EnrollmentYear",
                table: "DegreeAwardBatches");

            migrationBuilder.AlterColumn<Guid>(
                name: "GraduationAuditResultId",
                table: "DegreeAwardResults",
                type: "char(36)",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "char(36)",
                oldNullable: true);
        }
    }
}
