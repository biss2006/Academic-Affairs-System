using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class AttendanceAppeal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AppealStatus",
                table: "AttendanceRecords",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "AppealReason",
                table: "AttendanceRecords",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AppealSubmittedAt",
                table: "AttendanceRecords",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AppealReviewComment",
                table: "AttendanceRecords",
                type: "varchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AppealReviewedAt",
                table: "AttendanceRecords",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_AppealStatus",
                table: "AttendanceRecords",
                column: "AppealStatus");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AttendanceRecords_AppealStatus",
                table: "AttendanceRecords");

            migrationBuilder.DropColumn(name: "AppealReviewedAt", table: "AttendanceRecords");
            migrationBuilder.DropColumn(name: "AppealReviewComment", table: "AttendanceRecords");
            migrationBuilder.DropColumn(name: "AppealSubmittedAt", table: "AttendanceRecords");
            migrationBuilder.DropColumn(name: "AppealReason", table: "AttendanceRecords");
            migrationBuilder.DropColumn(name: "AppealStatus", table: "AttendanceRecords");
        }
    }
}
