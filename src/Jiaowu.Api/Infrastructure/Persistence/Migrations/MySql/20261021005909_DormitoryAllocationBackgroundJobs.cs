using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class DormitoryAllocationBackgroundJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAt",
                table: "DormitoryAllocationBatches",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ErrorMessage",
                table: "DormitoryAllocationBatches",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestPayload",
                table: "DormitoryAllocationBatches",
                type: "longtext",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResultPayload",
                table: "DormitoryAllocationBatches",
                type: "longtext",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "DormitoryAllocationBatches",
                type: "int",
                nullable: false,
                defaultValue: 4);

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryAllocationBatches_Status_CreatedAt",
                table: "DormitoryAllocationBatches",
                columns: new[] { "Status", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DormitoryAllocationBatches_Status_CreatedAt",
                table: "DormitoryAllocationBatches");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                table: "DormitoryAllocationBatches");

            migrationBuilder.DropColumn(
                name: "ErrorMessage",
                table: "DormitoryAllocationBatches");

            migrationBuilder.DropColumn(
                name: "RequestPayload",
                table: "DormitoryAllocationBatches");

            migrationBuilder.DropColumn(
                name: "ResultPayload",
                table: "DormitoryAllocationBatches");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "DormitoryAllocationBatches");
        }
    }
}
