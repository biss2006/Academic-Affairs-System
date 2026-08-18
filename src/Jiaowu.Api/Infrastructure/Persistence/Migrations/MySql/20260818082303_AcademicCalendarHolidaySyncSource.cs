using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class AcademicCalendarHolidaySyncSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsOffDay",
                table: "AcademicCalendarEvents",
                type: "tinyint(1)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Source",
                table: "AcademicCalendarEvents",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SourceYear",
                table: "AcademicCalendarEvents",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AcademicCalendarEvents_AcademicTermId_Source_SourceYear_Star~",
                table: "AcademicCalendarEvents",
                columns: new[] { "AcademicTermId", "Source", "SourceYear", "StartsOn" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AcademicCalendarEvents_AcademicTermId_Source_SourceYear_Star~",
                table: "AcademicCalendarEvents");

            migrationBuilder.DropColumn(
                name: "IsOffDay",
                table: "AcademicCalendarEvents");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "AcademicCalendarEvents");

            migrationBuilder.DropColumn(
                name: "SourceYear",
                table: "AcademicCalendarEvents");
        }
    }
}
