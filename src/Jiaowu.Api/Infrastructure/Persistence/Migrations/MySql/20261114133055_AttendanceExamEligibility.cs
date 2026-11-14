using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261114133055_AttendanceExamEligibility : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "PeriodCount",
            table: "AttendanceSheets",
            type: "int",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.CreateTable(
            name: "ExamEligibilityDecisions",
            columns: table => new
            {
                TeachingTaskId = table.Column<Guid>(type: "char(36)", nullable: false),
                StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                Cancelled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                PreviousExamStatus = table.Column<int>(type: "int", nullable: true),
                PreviousGradeResult = table.Column<int>(type: "int", nullable: true),
                Comment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ExamEligibilityDecisions", x => new { x.TeachingTaskId, x.StudentId });
                table.ForeignKey(
                    name: "FK_ExamEligibilityDecisions_Students_StudentId",
                    column: x => x.StudentId,
                    principalTable: "Students",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ExamEligibilityDecisions_TeachingTasks_TeachingTaskId",
                    column: x => x.TeachingTaskId,
                    principalTable: "TeachingTasks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_ExamEligibilityDecisions_StudentId",
            table: "ExamEligibilityDecisions",
            column: "StudentId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ExamEligibilityDecisions");

        migrationBuilder.DropColumn(
            name: "PeriodCount",
            table: "AttendanceSheets");
    }
}
