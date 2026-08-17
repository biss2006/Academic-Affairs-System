using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ScheduleOptimizationSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ScheduleOptimizationSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherSameDayWeight = table.Column<int>(type: "int", nullable: false),
                    ClassSameDayWeight = table.Column<int>(type: "int", nullable: false),
                    ClassGapWeight = table.Column<int>(type: "int", nullable: false),
                    ConsecutiveClassWeight = table.Column<int>(type: "int", nullable: false),
                    EarlyPeriodPenalty = table.Column<int>(type: "int", nullable: false),
                    LatePeriodPenalty = table.Column<int>(type: "int", nullable: false),
                    RoomCapacityWasteWeight = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduleOptimizationSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ScheduleOptimizationSettings_AcademicTerms_AcademicTermId",
                        column: x => x.AcademicTermId,
                        principalTable: "AcademicTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleOptimizationSettings_AcademicTermId",
                table: "ScheduleOptimizationSettings",
                column: "AcademicTermId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ScheduleOptimizationSettings");
        }
    }
}
