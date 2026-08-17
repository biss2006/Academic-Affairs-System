using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ScheduleGeneticSearchSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "GeneticGenerationCount",
                table: "ScheduleOptimizationSettings",
                type: "int",
                nullable: false,
                defaultValue: 80);

            migrationBuilder.AddColumn<int>(
                name: "GeneticMutationRatePercent",
                table: "ScheduleOptimizationSettings",
                type: "int",
                nullable: false,
                defaultValue: 12);

            migrationBuilder.AddColumn<int>(
                name: "GeneticPopulationSize",
                table: "ScheduleOptimizationSettings",
                type: "int",
                nullable: false,
                defaultValue: 32);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GeneticGenerationCount",
                table: "ScheduleOptimizationSettings");

            migrationBuilder.DropColumn(
                name: "GeneticMutationRatePercent",
                table: "ScheduleOptimizationSettings");

            migrationBuilder.DropColumn(
                name: "GeneticPopulationSize",
                table: "ScheduleOptimizationSettings");
        }
    }
}
