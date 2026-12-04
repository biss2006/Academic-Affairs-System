using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261204023658_ScheduleQualityPreferences : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "CrossCampusTransferWeight",
            table: "ScheduleOptimizationSettings",
            type: "int",
            nullable: false,
            defaultValue: 400);

        migrationBuilder.AddColumn<int>(
            name: "DailyOverloadWeight",
            table: "ScheduleOptimizationSettings",
            type: "int",
            nullable: false,
            defaultValue: 180);

        migrationBuilder.AddColumn<int>(
            name: "LongBreakWeight",
            table: "ScheduleOptimizationSettings",
            type: "int",
            nullable: false,
            defaultValue: 350);

        migrationBuilder.AddColumn<int>(
            name: "TeacherGapWeight",
            table: "ScheduleOptimizationSettings",
            type: "int",
            nullable: false,
            defaultValue: 90);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CrossCampusTransferWeight",
            table: "ScheduleOptimizationSettings");

        migrationBuilder.DropColumn(
            name: "DailyOverloadWeight",
            table: "ScheduleOptimizationSettings");

        migrationBuilder.DropColumn(
            name: "LongBreakWeight",
            table: "ScheduleOptimizationSettings");

        migrationBuilder.DropColumn(
            name: "TeacherGapWeight",
            table: "ScheduleOptimizationSettings");
    }
}
