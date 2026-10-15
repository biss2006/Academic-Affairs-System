using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class CourseGradeEvaluationMethods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EvaluationMethod",
                table: "GradeSheets",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "IsPassed",
                table: "GradeRecords",
                type: "tinyint(1)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Result",
                table: "GradeRecords",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GradeEvaluationMethod",
                table: "Courses",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.Sql(
                "UPDATE `GradeRecords` SET `IsPassed` = CASE " +
                "WHEN `ExamStatus` = 4 THEN 1 " +
                "WHEN `TotalScore` >= 60 THEN 1 " +
                "WHEN `TotalScore` < 60 THEN 0 ELSE NULL END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EvaluationMethod",
                table: "GradeSheets");

            migrationBuilder.DropColumn(
                name: "IsPassed",
                table: "GradeRecords");

            migrationBuilder.DropColumn(
                name: "Result",
                table: "GradeRecords");

            migrationBuilder.DropColumn(
                name: "GradeEvaluationMethod",
                table: "Courses");
        }
    }
}
