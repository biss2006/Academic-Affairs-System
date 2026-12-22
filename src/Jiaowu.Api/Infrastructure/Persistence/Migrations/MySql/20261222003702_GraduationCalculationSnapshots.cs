using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261222003702_GraduationCalculationSnapshots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "MissingCourseNamesEn",
            table: "GraduationAuditResults",
            type: "varchar(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "CalculationRequestedByUserId",
            table: "GraduationAuditBatches",
            type: "char(36)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ExceptionReasonEn",
            table: "DegreeAwardResults",
            type: "varchar(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "GraduationConclusionSnapshot",
            table: "DegreeAwardResults",
            type: "int",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "CalculationRequestedByUserId",
            table: "DegreeAwardBatches",
            type: "char(36)",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "MissingCourseNamesEn",
            table: "GraduationAuditResults");

        migrationBuilder.DropColumn(
            name: "CalculationRequestedByUserId",
            table: "GraduationAuditBatches");

        migrationBuilder.DropColumn(
            name: "ExceptionReasonEn",
            table: "DegreeAwardResults");

        migrationBuilder.DropColumn(
            name: "GraduationConclusionSnapshot",
            table: "DegreeAwardResults");

        migrationBuilder.DropColumn(
            name: "CalculationRequestedByUserId",
            table: "DegreeAwardBatches");
    }
}
