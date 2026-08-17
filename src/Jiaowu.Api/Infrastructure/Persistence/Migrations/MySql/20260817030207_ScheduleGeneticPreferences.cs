using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ScheduleGeneticPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PreferredDayOfWeeks",
                table: "TeachingTaskScheduleConstraints",
                type: "varchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreferredEarliestPeriod",
                table: "TeachingTaskScheduleConstraints",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreferredLatestPeriod",
                table: "TeachingTaskScheduleConstraints",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CoursePreferenceWeight",
                table: "ScheduleOptimizationSettings",
                type: "int",
                nullable: false,
                defaultValue: 180);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PreferredDayOfWeeks",
                table: "TeachingTaskScheduleConstraints");

            migrationBuilder.DropColumn(
                name: "PreferredEarliestPeriod",
                table: "TeachingTaskScheduleConstraints");

            migrationBuilder.DropColumn(
                name: "PreferredLatestPeriod",
                table: "TeachingTaskScheduleConstraints");

            migrationBuilder.DropColumn(
                name: "CoursePreferenceWeight",
                table: "ScheduleOptimizationSettings");
        }
    }
}
