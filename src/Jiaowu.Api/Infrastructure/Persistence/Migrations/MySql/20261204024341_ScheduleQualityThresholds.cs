using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261204024341_ScheduleQualityThresholds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "ClassConsecutivePeriodTarget",
            table: "ScheduleOptimizationSettings",
            type: "int",
            nullable: false,
            defaultValue: 4);

        migrationBuilder.AddColumn<int>(
            name: "CrossCampusTransferMinutes",
            table: "ScheduleOptimizationSettings",
            type: "int",
            nullable: false,
            defaultValue: 30);

        migrationBuilder.AddColumn<int>(
            name: "DailyPeriodTarget",
            table: "ScheduleOptimizationSettings",
            type: "int",
            nullable: false,
            defaultValue: 6);

        migrationBuilder.AddColumn<int>(
            name: "LongBreakMinutes",
            table: "ScheduleOptimizationSettings",
            type: "int",
            nullable: false,
            defaultValue: 60);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ClassConsecutivePeriodTarget",
            table: "ScheduleOptimizationSettings");

        migrationBuilder.DropColumn(
            name: "CrossCampusTransferMinutes",
            table: "ScheduleOptimizationSettings");

        migrationBuilder.DropColumn(
            name: "DailyPeriodTarget",
            table: "ScheduleOptimizationSettings");

        migrationBuilder.DropColumn(
            name: "LongBreakMinutes",
            table: "ScheduleOptimizationSettings");
    }
}
